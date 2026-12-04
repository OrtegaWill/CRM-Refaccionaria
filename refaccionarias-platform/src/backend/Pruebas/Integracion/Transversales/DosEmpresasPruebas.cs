using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Automotriz;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// <c>pruebas-integracion.md</c> §4, PI-PLA-05 (IT-128): dos empresas en la misma instalación, cada una con su sesión y su PC. Terceros, catálogo, precios y
/// documentos quedan aislados (BR-CORE-001, BR-CORE-002); el catálogo automotriz de plataforma se comparte. Datos ficticios.
/// </summary>
public sealed class DosEmpresasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string PcDeB = "terminal-de-la-empresa-dos-ficticia";

    private sealed record Empresa(string Token, string Pc);

    private sealed record Datos(string Tercero, string Concepto, string Lista, string Documento);

    [Fact(Timeout = 300_000)]
    public async Task PI_PLA_05_dos_empresas_aislan_terceros_catalogo_precios_y_documentos_y_comparten_el_catalogo_automotriz_de_plataforma()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        // La PC de la empresa dos es una PC real de SYN, de tipo administración: la terminal de desarrollo es de la empresa uno.
        var pc = await e.PcAsync("activa", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET tipo = 'administracion' WHERE id = UUID_TO_BIN('{pc}')");
        e.Verificador.Conocer(PcDeB, new(pc, EscenarioDeSesion.SucursalDeOtraEmpresaId, EstadoDeDispositivo.Activo));
        string[] permisos = [.. EscenarioVentas.Todos.Concat(EscenarioAutomotriz.Todos).Distinct()];
        var a = new Empresa(await AdministradorAsync(e, "admin-uno", EscenarioDeSesion.EmpresaId, permisos, EscenarioDeSesion.LaDeDesarrollo), EscenarioDeSesion.LaDeDesarrollo);
        var b = new Empresa(await AdministradorAsync(e, "admin-dos", EscenarioDeSesion.OtraEmpresaId, permisos, PcDeB), PcDeB);

        // Los mismos códigos y el mismo nombre de tercero en las dos: ninguna estorba a la otra.
        var deA = await OperarAsync(e, a, "Uno", 417.63m);
        var deB = await OperarAsync(e, b, "Dos", 852.19m);

        foreach (var (quien, propio, ajeno) in new[] { (a, deA, deB), (b, deB, deA) })
        {
            foreach (var (ruta, mio, suyo) in new[]
            {
                ("/api/v1/ter/terceros", propio.Tercero, ajeno.Tercero),
                ("/api/v1/cat/conceptos", propio.Concepto, ajeno.Concepto),
                ("/api/v1/cat/listas-precio", propio.Lista, ajeno.Lista),
                ("/api/v1/ven/documentos", propio.Documento, ajeno.Documento),
            })
            {
                var lista = await PedirAsync(e, quien, HttpMethod.Get, ruta);
                Assert.True(lista.Estado == HttpStatusCode.OK, ruta + " " + lista.Texto);
                Assert.Contains(mio, lista.Texto, StringComparison.Ordinal);
                Assert.DoesNotContain(suyo, lista.Texto, StringComparison.Ordinal);
            }

            foreach (var ruta in new[] { $"/api/v1/ter/terceros/{ajeno.Tercero}", $"/api/v1/cat/conceptos/{ajeno.Concepto}", $"/api/v1/ven/documentos/{ajeno.Documento}" })
            {
                var r = await PedirAsync(e, quien, HttpMethod.Get, ruta);
                Assert.True(r.Estado == HttpStatusCode.NotFound, ruta + " " + r.Numero + " " + r.Texto);
            }

            // Ni vender el concepto de la otra ni ponerle precio.
            var venta = await PedirAsync(e, quien, HttpMethod.Post, "/api/v1/ven/precios/calcular", new { lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = ajeno.Concepto, cantidad = 1m } } });
            Assert.True(venta.Numero is 404 or 422, venta.Numero + " " + venta.Texto);
            var precio = await PedirAsync(e, quien, HttpMethod.Post, "/api/v1/cat/precios", new { conceptoId = ajeno.Concepto, listaPrecioId = propio.Lista, importe = 1m });
            Assert.True(precio.Numero is 404 or 422, precio.Numero + " " + precio.Texto);
        }

        Assert.Equal(2, await e.ContarAsync("ven_documento"));

        // El catálogo automotriz de plataforma (sin empresa) lo ven las dos; lo propio de una empresa, solo ella.
        _ = await e.MarcaAsync("PLAT", "Marca de Plataforma Ficticia", null);
        _ = await e.MarcaAsync("SOLOA", "Marca Propia de Uno", EscenarioDeSesion.EmpresaId);
        var marcasA = await PedirAsync(e, a, HttpMethod.Get, "/api/v1/aut/vehiculos/marcas");
        var marcasB = await PedirAsync(e, b, HttpMethod.Get, "/api/v1/aut/vehiculos/marcas");
        Assert.True(marcasA.Estado == HttpStatusCode.OK && marcasB.Estado == HttpStatusCode.OK, marcasA.Texto + marcasB.Texto);
        Assert.Contains("Marca de Plataforma Ficticia", marcasA.Texto, StringComparison.Ordinal);
        Assert.Contains("Marca de Plataforma Ficticia", marcasB.Texto, StringComparison.Ordinal);
        Assert.Contains("Marca Propia de Uno", marcasA.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Marca Propia de Uno", marcasB.Texto, StringComparison.Ordinal);
    }

    private static async Task<string> AdministradorAsync(EscenarioDeSesion e, string nombre, Guid empresa, string[] permisos, string pc)
    {
        var usuario = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearUsuario>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, empresa, nombre, "Persona " + nombre, EscenarioDeSesion.Contrasena, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var solicitante = SolicitanteDePrueba.Con(permisos);
        var rol = await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, empresa, new DatosDeRol("rol-" + nombre, [.. permisos.Select(p => new ConcesionSolicitada(p, null))]), solicitante, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(rol.EsCorrecto, rol.Error?.Mensaje);
        var asignada = await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, empresa, usuario.Id, rol.Valor.Id, TipoDeAlcance.Empresa, empresa, solicitante, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        await e.LiberarDelCambioDeContrasenaAsync(usuario.Id);
        var inicio = await e.IniciarAsync(nombre, dispositivo: pc);
        Assert.True(inicio.EsCorrecto, inicio.Error?.Mensaje);
        return inicio.Valor.Sesion!.Tokens.TokenAcceso;
    }

    private static Task<RespuestaHttp> PedirAsync(EscenarioDeSesion e, Empresa quien, HttpMethod metodo, string ruta, object? cuerpo = null) =>
        e.EnviarAsync(metodo, ruta, quien.Token, cuerpo, quien.Pc);

    private static async Task<string> CrearAsync(EscenarioDeSesion e, Empresa quien, string ruta, object cuerpo)
    {
        var r = await PedirAsync(e, quien, HttpMethod.Post, ruta, cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, ruta + " " + r.Texto);
        return r.Propiedad("id")!;
    }

    /// <summary>Por la API y desde la PC de la empresa: tercero, unidad, lista, servicio con precio, serie y una venta.</summary>
    private static async Task<Datos> OperarAsync(EscenarioDeSesion e, Empresa quien, string marca, decimal importe)
    {
        var tercero = await CrearAsync(e, quien, "/api/v1/ter/terceros", new { tipoPersona = "moral", nombre = "Cliente Compartido de Nombre " + marca, roles = new[] { "cliente" }, confirmaDistinto = true });
        var unidad = await CrearAsync(e, quien, "/api/v1/cat/unidades", new { clave = "PZA", nombre = "Pieza" });
        var lista = await CrearAsync(e, quien, "/api/v1/cat/listas-precio", new { clave = "MOSTRADOR", nombre = "Lista " + marca, impuestoIncluido = true });
        var concepto = await CrearAsync(e, quien, "/api/v1/cat/conceptos", new { tipo = "servicio", codigo = "MISMO-1", nombre = "Servicio de " + marca, unidadMedidaId = unidad, impuestoIds = Array.Empty<string>() });
        _ = await CrearAsync(e, quien, "/api/v1/cat/precios", new { conceptoId = concepto, listaPrecioId = lista, importe });
        _ = await CrearAsync(e, quien, "/api/v1/core/series", new { tipoDocumento = "ven.documento", prefijo = "V-", siguiente = 1, longitud = 6 });
        var parametro = await PedirAsync(e, quien, HttpMethod.Put, "/api/v1/core/parametros/ven.lista_precio_por_omision", new { nivel = "empresa", valor = lista });
        Assert.True(parametro.Estado == HttpStatusCode.OK, parametro.Texto);
        var documento = EscenarioVentas.NuevoId();
        var venta = await PedirAsync(e, quien, HttpMethod.Post, "/api/v1/ven/documentos", EscenarioVentas.CuerpoDeVenta(documento, [new(concepto, 1m)], importe, tercero));
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        return new Datos(tercero, concepto, lista, documento);
    }
}
