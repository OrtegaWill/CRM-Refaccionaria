using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>SPEC-TER-001 §5.1, §6.4, §7, §8 y §10 (IT-023): unidades, identificador único, propietario vigente, historial, baja y cambio de propietario.</summary>
public sealed class UnidadesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    [Fact(Timeout = 120_000)]
    public async Task AC_TER_02_el_cambio_de_propietario_cierra_una_vigencia_abre_otra_y_el_anterior_deja_de_ver_la_unidad()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.TerceroOkAsync(admin, "Ana");
        var beto = await e.TerceroOkAsync(admin, "Beto");
        var (_, unidad) = await e.TipoYUnidadAsync(admin, ana);
        var inicio = e.Reloj.Ahora;
        e.Reloj.Avanzar(TimeSpan.FromHours(5));

        var cambio = await e.PublicarAsync($"/api/v1/ter/unidades/{unidad}/cambiar-propietario", admin, new { nuevoPropietarioId = beto, motivo = "Venta de la unidad", version = 1 });

        Assert.Equal(HttpStatusCode.OK, cambio.Estado);
        Assert.Equal(ana, cambio.Cuerpo.GetProperty("propietarioAnterior").GetProperty("terceroId").GetString());
        Assert.Equal(beto, cambio.Cuerpo.GetProperty("propietarioNuevo").GetProperty("terceroId").GetString());
        Assert.Equal(beto, cambio.Cuerpo.GetProperty("unidad").GetProperty("propietarioActual").GetProperty("terceroId").GetString());
        Assert.Equal(1, await e.ContarAsync("ter_unidad_propietario", "hasta IS NULL"));
        var deAna = await e.ObtenerAsync($"/api/v1/ter/unidades?clienteId={ana}", admin);
        var deBeto = await e.ObtenerAsync($"/api/v1/ter/unidades?clienteId={beto}", admin);
        var propietarios = await e.ObtenerAsync($"/api/v1/ter/unidades/{unidad}/propietarios", admin);
        Assert.Equal(0, deAna.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, deBeto.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(System.Text.Json.JsonValueKind.Array, propietarios.Cuerpo.ValueKind);
        Assert.Equal(["Beto", "Ana"], propietarios.Cuerpo.EnumerateArray().Select(p => p.GetProperty("nombre").GetString()));
        await using var alcance = e.Servicios.CreateAsyncScope();
        var unidades = alcance.ServiceProvider.GetRequiredService<IUnidades>();
        Assert.Equal(Guid.Parse(ana), await unidades.PropietarioEnAsync(EscenarioDeSesion.EmpresaId, Guid.Parse(unidad), inicio.AddHours(1), default));
        Assert.Equal(Guid.Parse(beto), await unidades.PropietarioEnAsync(EscenarioDeSesion.EmpresaId, Guid.Parse(unidad), e.Reloj.Ahora.AddHours(1), default));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ter_unidad' AND accion = 'cambiar_propietario' AND valores_nuevos LIKE '%Venta de la unidad%'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.unidad.propietario_cambiado'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TER_001_8_una_unidad_repetida_responde_con_la_existente_y_ofrece_el_cambio_de_propietario()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.TerceroOkAsync(admin, "Ana");
        var beto = await e.TerceroOkAsync(admin, "Beto");
        var (tipo, unidad) = await e.TipoYUnidadAsync(admin, ana, "PLACA-1");

        var deOtro = await e.PublicarAsync("/api/v1/ter/unidades", admin, new { tipoUnidadId = tipo, identificador = "placa-1", descripcion = "Otra", propietarioId = beto });
        var delMismo = await e.PublicarAsync("/api/v1/ter/unidades", admin, new { tipoUnidadId = tipo, identificador = "PLACA-1", descripcion = "Otra", propietarioId = ana });
        var exacta = await e.ObtenerAsync("/api/v1/ter/unidades?identificador=placa-1", admin);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, deOtro.Estado);
        Assert.Equal("ter.unidad.identificador_repetido", deOtro.Codigo);
        Assert.Equal(unidad, deOtro.Cuerpo.GetProperty("existente").GetProperty("id").GetString());
        Assert.Equal("Ana", deOtro.Cuerpo.GetProperty("existente").GetProperty("propietarioActual").GetProperty("nombre").GetString());
        Assert.True(deOtro.Cuerpo.GetProperty("ofreceCambioPropietario").GetBoolean());
        Assert.False(delMismo.Cuerpo.GetProperty("ofreceCambioPropietario").GetBoolean());
        Assert.Equal(1, exacta.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, await e.ContarAsync("ter_unidad"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_TER_004_las_reglas_del_propietario_y_de_la_baja()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.TerceroOkAsync(admin, "Ana");
        var proveedor = await e.TerceroOkAsync(admin, "Solo proveedor", roles: ["proveedor"]);
        var (tipo, unidad) = await e.TipoYUnidadAsync(admin, ana);

        var mismo = await e.PublicarAsync($"/api/v1/ter/unidades/{unidad}/cambiar-propietario", admin, new { nuevoPropietarioId = ana, version = 1 });
        var noCliente = await e.PublicarAsync($"/api/v1/ter/unidades/{unidad}/cambiar-propietario", admin, new { nuevoPropietarioId = proveedor, version = 1 });
        var altaNoCliente = await e.PublicarAsync("/api/v1/ter/unidades", admin, new { tipoUnidadId = tipo, identificador = "Z-1", descripcion = "x", propietarioId = proveedor });
        var baja = await e.ReemplazarAsync($"/api/v1/ter/unidades/{unidad}", admin, new { estado = "baja", lecturaUso = 1500m, version = 1 });
        var activas = await e.ObtenerAsync("/api/v1/ter/unidades", admin);
        var enBaja = await e.ObtenerAsync("/api/v1/ter/unidades?estado=baja", admin);
        var todas = await e.ObtenerAsync("/api/v1/ter/unidades?estado=todos", admin);
        var cambiaEnBaja = await e.PublicarAsync($"/api/v1/ter/unidades/{unidad}/cambiar-propietario", admin, new { nuevoPropietarioId = await e.TerceroOkAsync(admin, "Carla"), version = 2 });
        var reactiva = await e.ReemplazarAsync($"/api/v1/ter/unidades/{unidad}", admin, new { estado = "activa", version = 2 });
        var vieja = await e.ReemplazarAsync($"/api/v1/ter/unidades/{unidad}", admin, new { descripcion = "x", version = 1 });
        var borrar = await e.EliminarAsync($"/api/v1/ter/unidades/{unidad}", admin);

        Assert.Equal("ter.unidad.mismo_propietario", mismo.Codigo);
        Assert.Equal("ter.unidad.propietario_no_valido", noCliente.Codigo);
        Assert.Equal("ter.unidad.propietario_no_valido", altaNoCliente.Codigo);
        Assert.Equal(HttpStatusCode.OK, baja.Estado);
        Assert.Equal(0, activas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, enBaja.Cuerpo.GetProperty("total").GetInt32());
        // Diseño 2026-12: «todos» quita el filtro de estado.
        Assert.Equal(1, todas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("ter.unidad.en_baja", cambiaEnBaja.Codigo);
        Assert.Equal("activa", reactiva.Propiedad("estado"));
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, borrar.Estado);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ter_unidad' AND accion = 'baja' AND valores_nuevos LIKE '%lecturaUso%'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ter_unidad' AND accion = 'reactivar'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_TER_concurrencia_dos_cambios_de_propietario_con_la_misma_version_solo_uno_se_aplica()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.TerceroOkAsync(admin, "Ana");
        var (_, unidad) = await e.TipoYUnidadAsync(admin, ana);
        var nuevos = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            nuevos.Add(await e.TerceroOkAsync(admin, "Cliente " + i));
        }

        var respuestas = await Task.WhenAll(nuevos.Select(n => e.PublicarAsync($"/api/v1/ter/unidades/{unidad}/cambiar-propietario", admin, new { nuevoPropietarioId = n, version = 1 })));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.OK), r => Assert.Equal("core.version_obsoleta", r.Codigo));
        Assert.Equal(1, await e.ContarAsync("ter_unidad_propietario", "hasta IS NULL"));
        Assert.Equal(2, await e.ContarAsync("ter_unidad_propietario"));
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_TER_011_las_clasificaciones_y_los_tipos_de_unidad_no_traen_semilla_y_se_administran()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        var vacia = await e.ObtenerAsync("/api/v1/ter/clasificaciones", admin);
        var tiposVacios = await e.ObtenerAsync("/api/v1/ter/tipos-unidad", admin);
        var creada = await e.PublicarAsync("/api/v1/ter/clasificaciones", admin, new { clave = "PRUEBA", nombre = "Clasificación de prueba" });
        var repetida = await e.PublicarAsync("/api/v1/ter/clasificaciones", admin, new { clave = "PRUEBA", nombre = "Otra" });
        var tercero = await e.PublicarAsync("/api/v1/ter/terceros", admin, new { tipoPersona = "moral", nombre = "Con clasificación", clasificacionId = creada.Propiedad("id"), confirmaDistinto = true });
        var inexistente = await e.PublicarAsync("/api/v1/ter/terceros", admin, new { tipoPersona = "moral", nombre = "Sin clasificación válida", clasificacionId = Guid.NewGuid(), confirmaDistinto = true });
        var tipoMalo = await e.PublicarAsync("/api/v1/ter/tipos-unidad", admin, new { clave = "X", nombre = "X", medidaUso = "metros" });

        Assert.Equal(0, vacia.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, tiposVacios.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Created, creada.Estado);
        Assert.Equal("ter.clasificacion.clave_repetida", repetida.Codigo);
        Assert.Equal(HttpStatusCode.Created, tercero.Estado);
        Assert.Equal("ter.tercero.clasificacion_no_valida", inexistente.Codigo);
        Assert.Equal("core.datos_invalidos", tipoMalo.Codigo);
    }
}
