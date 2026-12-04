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
        var id = await e.ConceptoOkAsync(admin, unidad, "C-1", costo: 55.5m);
        var cambio = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { costoReferencia = 77.25m, version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        var ruta = $"/api/v1/core/bitacora?desde={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("O"))}"
            + $"&hasta={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"))}&entidad=cat_concepto&entidadId={id}&tamano=50";

        var visible = await e.ObtenerAsync(ruta, conCosto);
        var oculto = await e.ObtenerAsync(ruta, sinCosto);

        Assert.True(oculto.Estado == HttpStatusCode.OK, oculto.Texto);
        Assert.Contains("55.5", visible.Texto, StringComparison.Ordinal);
        Assert.Contains("77.25", visible.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("55.5", oculto.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("77.25", oculto.Texto, StringComparison.Ordinal);
        var registros = oculto.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(r => r.GetProperty("accion").GetString()!);
        Assert.Equal("[oculto]", registros["costo"].GetProperty("valoresAnteriores").GetProperty("costoReferencia").GetString());
        Assert.Equal("[oculto]", registros["costo"].GetProperty("valoresNuevos").GetProperty("costoReferencia").GetString());
        Assert.Equal("[oculto]", registros["alta"].GetProperty("valoresNuevos").GetProperty("costoReferencia").GetString());
        // Lo que no es costo se sigue entregando.
        Assert.Equal("C-1", registros["alta"].GetProperty("valoresNuevos").GetProperty("codigo").GetString());
        Assert.Equal(JsonValueKind.Null, registros["alta"].GetProperty("valoresAnteriores").ValueKind);
    }
}
