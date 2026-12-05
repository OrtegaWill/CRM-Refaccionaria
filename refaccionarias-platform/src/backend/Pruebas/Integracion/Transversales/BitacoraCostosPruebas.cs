using System.Net;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>SPEC-CORE-002 §9 (IT-158; DEC-195, pregunta 32): la consulta de la bitácora no entrega costos a quien no tiene el permiso de consultarlos. BR-CORE-003.</summary>
public sealed class BitacoraCostosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    [Fact(Timeout = 120_000)]
    public async Task CP_CORE_59_la_bitacora_oculta_los_costos_a_quien_no_tiene_cat_costo_consultar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");
        var conCosto = await e.UsuarioAsync("auditor-costos", PermisosDeCore.BitacoraConsultar, PermisosDeCatalogo.CostoConsultar);
        var sinCosto = await e.UsuarioAsync("auditor", PermisosDeCore.BitacoraConsultar);
        var unidad = await e.UnidadAsync(admin);
        var id = await e.ConceptoOkAsync(admin, unidad, "C-1", costo: 2417.63m);
        var cambio = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { costoReferencia = 3862.19m, version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        var ruta = $"/api/v1/core/bitacora?desde={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(-1).ToString("O"))}"
            + $"&hasta={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(1).ToString("O"))}&entidad=cat_concepto&entidadId={id}&tamano=50";

        var visible = await e.ObtenerAsync(ruta, conCosto);
        var oculto = await e.ObtenerAsync(ruta, sinCosto);

        Assert.True(oculto.Estado == HttpStatusCode.OK, oculto.Texto);
        Assert.Contains("2417.63", visible.Texto, StringComparison.Ordinal);
        Assert.Contains("3862.19", visible.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("2417.63", oculto.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("3862.19", oculto.Texto, StringComparison.Ordinal);
        var registros = oculto.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(r => r.GetProperty("accion").GetString()!);
        Assert.Equal("[oculto]", registros["costo"].GetProperty("valoresAnteriores").GetProperty("costoReferencia").GetString());
        Assert.Equal("[oculto]", registros["costo"].GetProperty("valoresNuevos").GetProperty("costoReferencia").GetString());
        Assert.Equal("[oculto]", registros["alta"].GetProperty("valoresNuevos").GetProperty("costoReferencia").GetString());
        // Lo que no es costo se sigue entregando.
        Assert.Equal("C-1", registros["alta"].GetProperty("valoresNuevos").GetProperty("codigo").GetString());
        Assert.Equal(JsonValueKind.Null, registros["alta"].GetProperty("valoresAnteriores").ValueKind);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N_09_SPEC_CAT_001_9_la_bitacora_oculta_el_margen_minimo_a_quien_no_tiene_cat_costo_consultar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");
        var conCosto = await e.UsuarioAsync("auditor-costos", PermisosDeCore.BitacoraConsultar, PermisosDeCatalogo.CostoConsultar);
        var sinCosto = await e.UsuarioAsync("auditor", PermisosDeCore.BitacoraConsultar);
        var concepto = await e.ConceptoOkAsync(admin, await e.UnidadAsync(admin), "M-1", costo: 80m);
        var alta = await e.ReemplazarAsync("/api/v1/cat/margenes-minimos", admin, new { conceptoId = concepto, porcentaje = 37.4183m });
        Assert.True(alta.Estado == HttpStatusCode.OK, alta.Texto);
        var cambio = await e.ReemplazarAsync("/api/v1/cat/margenes-minimos", admin, new { conceptoId = concepto, porcentaje = 41.6279m, version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        var ruta = $"/api/v1/core/bitacora?desde={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(-1).ToString("O"))}"
            + $"&hasta={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(1).ToString("O"))}&entidad=cat_margen_minimo&tamano=50";

        var visible = await e.ObtenerAsync(ruta, conCosto);
        var oculto = await e.ObtenerAsync(ruta, sinCosto);

        Assert.True(visible.Estado == HttpStatusCode.OK, visible.Texto);
        Assert.True(oculto.Estado == HttpStatusCode.OK, oculto.Texto);
        Assert.DoesNotContain("37.4183", oculto.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("41.6279", oculto.Texto, StringComparison.Ordinal);
        var conPermiso = visible.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(r => r.GetProperty("accion").GetString()!);
        Assert.Equal(37.4183m, conPermiso["alta"].GetProperty("valoresNuevos").GetProperty("margenMinimo").GetDecimal());
        Assert.Equal(37.4183m, conPermiso["cambio"].GetProperty("valoresAnteriores").GetProperty("margenMinimo").GetDecimal());
        Assert.Equal(41.6279m, conPermiso["cambio"].GetProperty("valoresNuevos").GetProperty("margenMinimo").GetDecimal());
        var sinPermiso = oculto.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(r => r.GetProperty("accion").GetString()!);
        Assert.Equal("[oculto]", sinPermiso["alta"].GetProperty("valoresNuevos").GetProperty("margenMinimo").GetString());
        Assert.Equal("[oculto]", sinPermiso["cambio"].GetProperty("valoresAnteriores").GetProperty("margenMinimo").GetString());
        Assert.Equal("[oculto]", sinPermiso["cambio"].GetProperty("valoresNuevos").GetProperty("margenMinimo").GetString());
        // Lo que no es costo ni margen se sigue entregando.
        Assert.Equal(concepto, sinPermiso["alta"].GetProperty("valoresNuevos").GetProperty("conceptoId").GetString());
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N_09_SPEC_CAT_001_9_los_registros_anteriores_del_margen_tampoco_se_ven_sin_cat_costo_consultar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");
        var conCosto = await e.UsuarioAsync("auditor-costos", PermisosDeCore.BitacoraConsultar, PermisosDeCatalogo.CostoConsultar);
        var sinCosto = await e.UsuarioAsync("auditor", PermisosDeCore.BitacoraConsultar);
        var unidad = await e.UnidadAsync(admin);
        foreach (var (codigo, margen) in new[] { ("M-1", 37.4183m), ("M-2", 53.9071m) })
        {
            var concepto = await e.ConceptoOkAsync(admin, unidad, codigo, costo: 80m);
            var alta = await e.ReemplazarAsync("/api/v1/cat/margenes-minimos", admin, new { conceptoId = concepto, porcentaje = margen });
            Assert.True(alta.Estado == HttpStatusCode.OK, alta.Texto);
        }

        // Se dejan como se escribían antes de IT-248, y uno pasa a ser de otra entidad que usa el mismo nombre de campo.
        await e.EjecutarAsync("UPDATE core_bitacora SET valores_nuevos = CAST(REPLACE(CAST(valores_nuevos AS CHAR), 'margenMinimo', 'porcentaje') AS JSON) WHERE entidad = 'cat_margen_minimo'");
        await e.EjecutarAsync("UPDATE core_bitacora SET entidad = 'ven_regla_descuento' WHERE entidad = 'cat_margen_minimo' AND JSON_EXTRACT(valores_nuevos, '$.porcentaje') > 50");
        var ruta = $"/api/v1/core/bitacora?desde={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(-1).ToString("O"))}"
            + $"&hasta={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(1).ToString("O"))}&tamano=50";

        var visible = await e.ObtenerAsync(ruta, conCosto);
        var oculto = await e.ObtenerAsync(ruta, sinCosto);

        Assert.True(visible.Estado == HttpStatusCode.OK, visible.Texto);
        Assert.True(oculto.Estado == HttpStatusCode.OK, oculto.Texto);
        Assert.Equal(37.4183m, ValorNuevo(visible.Cuerpo, "cat_margen_minimo").GetDecimal());
        Assert.Equal("[oculto]", ValorNuevo(oculto.Cuerpo, "cat_margen_minimo").GetString());
        Assert.DoesNotContain("37.4183", oculto.Texto, StringComparison.Ordinal);
        Assert.Equal(53.9071m, ValorNuevo(oculto.Cuerpo, "ven_regla_descuento").GetDecimal());

        static JsonElement ValorNuevo(JsonElement cuerpo, string entidad) => cuerpo.GetProperty("datos").EnumerateArray()
            .Single(r => r.GetProperty("entidad").GetString() == entidad).GetProperty("valoresNuevos").GetProperty("porcentaje");
    }
}
