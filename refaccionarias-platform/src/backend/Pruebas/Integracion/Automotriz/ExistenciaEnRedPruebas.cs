using System.Net;
using System.Text.Json;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;
using static Plataforma.Pruebas.Integracion.Inventarios.EscenarioExistenciaRed;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// IT-458, V1D-AU1 (SPEC-INV-003 §5.3, SPEC-AUT-001 §5.1, BR-AUT-006, BR-CORE-001 y 002): la ficha de parte dice si otras sucursales tienen el concepto, con la fecha del corte, sin precio
/// ni costo, sin la sucursal propia y sin cantidad exacta si no hay permiso; y sigue funcionando si no hay datos o la consulta falla. Los literales son propios de la prueba. Datos ficticios.
/// </summary>
public sealed class ExistenciaEnRedPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Ficha(string concepto) => $"/api/v1/aut/partes/{concepto}/ficha";

    private static readonly Guid Vecina = Guid.Parse("00000000-0000-7000-8000-0000000000a1");

    private sealed record Escena(EscenarioDeSesion E, string Admin, string Almacen, string Unidad, string Tipo, string C1);

    private static async Task<Escena> EscenaAsync(EscenarioDeSesion e)
    {
        var admin = await e.AdminAutAsync("admin", [.. EscenarioAutomotriz.Todos.Concat(EscenarioInventarios.Todos).Append(PermisosDeCore.ModuloHabilitar).Distinct()]);
        var unidad = await e.UnidadAsync(admin);
        var almacen = await e.AlmacenAsync(admin);
        var tipo = (await e.TipoParteAsync("tred", "tipo", false)).ToString();
        var c1 = await ConceptoConExistenciaAsync(e, admin, unidad, almacen, "RED-AUT-1", 7m);
        return new Escena(e, admin, almacen, unidad, tipo, c1);
    }

    private static async Task<string> ConceptoConExistenciaAsync(EscenarioDeSesion e, string admin, string unidad, string almacen, string codigo, decimal existencia)
    {
        var concepto = (await e.ConceptoAsync(admin, unidad, codigo)).Propiedad("id")!;
        Assert.True((await e.EntradaAsync(admin, concepto, almacen, existencia, 10m)).EsCorrecto);
        return concepto;
    }

    /// <summary>S1 publica su disponible y S2 lo guarda, como lo hará el flujo de cambios.</summary>
    private static async Task PublicarYAplicarAsync(EscenarioDeSesion e)
    {
        Assert.True(await e.PublicarS1Async() > 0);
        foreach (var evento in await e.EventosPublicadosAsync())
        {
            Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(Sobre(evento.Texto))).Tipo);
        }
    }

    /// <summary>Un usuario de S2 que consulta fichas y existencia, sin la cantidad exacta de la red (la primera vez da de alta la terminal de S2).</summary>
    private static Task<string> MostradorS2Async(EscenarioDeSesion e) =>
        e.UsuarioDeS2Async("mostrador", true, PermisosDeCatalogo.ProductoConsultar, PermisosDeInventarios.ExistenciaConsultar);

    [Fact(Timeout = 240_000)]
    public async Task AC_AUT_ER_1_y_2_la_ficha_en_S2_dice_que_S1_tiene_con_su_corte_sin_cantidad_salvo_con_el_permiso_y_sin_precio_ni_costo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var s = await EscenaAsync(e);
        await PublicarYAplicarAsync(e);
        var mostrador = await MostradorS2Async(e);
        var gerente = await e.UsuarioDeS2Async("gerente", false, PermisosDeCatalogo.ProductoConsultar, PermisosDeInventarios.ExistenciaConsultar, PermisosDeInventarios.ExistenciaConsultarRedCantidad);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(7));

        var r = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ficha(s.C1), mostrador);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var red = r.Cuerpo.GetProperty("existenciaEnRed");
        Assert.True(red.GetProperty("hayEnOtrasSucursales").GetBoolean());
        Assert.Equal(e.Reloj.Ahora.AddMinutes(-7), red.GetProperty("fechaCorte").GetDateTimeOffset());
        var sucursal = Assert.Single(red.GetProperty("sucursales").EnumerateArray());
        Assert.Equal(S1.ToString(), sucursal.GetProperty("sucursalId").GetString());
        Assert.True(sucursal.GetProperty("hayExistencia").GetBoolean());
        Assert.Equal(7, sucursal.GetProperty("antiguedadMin").GetInt32());
        Assert.Equal("vigente", sucursal.GetProperty("estadoDato").GetString());
        Assert.False(sucursal.TryGetProperty("disponible", out _), red.GetRawText());
        AssertSinDinero(red);
        Assert.DoesNotContain(S2.ToString(), red.GetRawText(), StringComparison.Ordinal);
        // Que otra sucursal tenga no cambia la acción ni promete nada: sin existencia propia sigue en cotizar (BR-AUT-006).
        Assert.Equal("cotizar", r.Cuerpo.GetProperty("accion").GetString());

        var conCantidad = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ficha(s.C1), gerente);
        var detalle = conCantidad.Cuerpo.GetProperty("existenciaEnRed").GetProperty("sucursales")[0];
        Assert.Equal(7m, detalle.GetProperty("disponible").GetDecimal());
        AssertSinDinero(conCantidad.Cuerpo.GetProperty("existenciaEnRed"));
    }

    private static void AssertSinDinero(JsonElement elemento)
    {
        var texto = elemento.GetRawText();
        Assert.DoesNotContain("precio", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("costo", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tiempo", texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AUT_ER_3_sin_dato_o_con_cero_en_la_red_dice_que_no_hay_y_la_ficha_cotiza_y_otra_empresa_y_la_propia_sucursal_no_cuentan()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var s = await EscenaAsync(e);
        var mostrador = await MostradorS2Async(e);

        var sinDato = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ficha(s.C1), mostrador);
        Assert.Equal(HttpStatusCode.OK, sinDato.Estado);
        var vacia = sinDato.Cuerpo.GetProperty("existenciaEnRed");
        Assert.False(vacia.GetProperty("hayEnOtrasSucursales").GetBoolean());
        Assert.Empty(vacia.GetProperty("sucursales").EnumerateArray());
        Assert.False(vacia.TryGetProperty("fechaCorte", out _));
        Assert.Equal("cotizar", sinDato.Cuerpo.GetProperty("accion").GetString());

        // S1 informa 0: hay una fila (sabemos que no hay), pero no «hay en otras sucursales».
        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(Sobre(Cuerpo(S1, e.Reloj.Ahora, (s.C1, 0m))))).Tipo);
        var enCero = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ficha(s.C1), mostrador);
        var rojo = enCero.Cuerpo.GetProperty("existenciaEnRed");
        Assert.False(rojo.GetProperty("hayEnOtrasSucursales").GetBoolean());
        Assert.False(Assert.Single(rojo.GetProperty("sucursales").EnumerateArray()).GetProperty("hayExistencia").GetBoolean());

        // Lo de otra empresa no se guarda (BR-CORE-001) y la propia sucursal no es «red»: en S1 la ficha no trae a S1.
        var ajena = await e.AplicarEnS2Async(Sobre(Cuerpo(EscenarioDeSesion.SucursalDeOtraEmpresaId, e.Reloj.Ahora, (s.C1, 9m)), EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId));
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, ajena.Tipo);
        var enS1 = await e.ObtenerAsync(Ficha(s.C1), s.Admin);
        Assert.Equal(HttpStatusCode.OK, enS1.Estado);
        var propia = enS1.Cuerpo.GetProperty("existenciaEnRed");
        Assert.False(propia.GetProperty("hayEnOtrasSucursales").GetBoolean());
        Assert.Empty(propia.GetProperty("sucursales").EnumerateArray());
        Assert.Equal("vender", enS1.Cuerpo.GetProperty("accion").GetString());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AUT_ER_5_sin_permiso_de_existencia_o_con_INV_deshabilitado_la_ficha_responde_sin_el_campo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var s = await EscenaAsync(e);
        await PublicarYAplicarAsync(e);
        var sinPermiso = await e.UsuarioDeS2Async("sin-existencia", true, PermisosDeCatalogo.ProductoConsultar);

        var r = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ficha(s.C1), sinPermiso);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.False(r.Cuerpo.TryGetProperty("existenciaEnRed", out _), r.Texto);
        Assert.Equal(s.C1, r.Cuerpo.GetProperty("concepto").GetProperty("id").GetString());

        foreach (var m in new[] { "com", "inv" })
        {
            (await e.PublicarAsync($"/api/v1/core/modulos/{m}/deshabilitar", s.Admin)).Es(HttpStatusCode.OK);
        }

        var sinInv = await e.ObtenerAsync(Ficha(s.C1), s.Admin);
        Assert.Equal(HttpStatusCode.OK, sinInv.Estado);
        Assert.False(sinInv.Cuerpo.TryGetProperty("existenciaEnRed", out _), sinInv.Texto);
        Assert.False(sinInv.Cuerpo.TryGetProperty("disponibilidad", out _));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AUT_ER_7_una_alternativa_que_otra_sucursal_tiene_sale_marcada_y_solo_hay_una_consulta_a_INV()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var s = await EscenaAsync(e);
        var c2 = await ConceptoConExistenciaAsync(e, s.Admin, s.Unidad, s.Almacen, "RED-AUT-2", 3m);
        var c3 = (await e.ConceptoAsync(s.Admin, s.Unidad, "RED-AUT-3")).Propiedad("id")!;
        var parte = await e.ParteAsync("RED-0001", "RED0001", Guid.Parse(s.Tipo));
        foreach (var c in new[] { s.C1, c2, c3 })
        {
            (await e.PublicarAsync("/api/v1/aut/vinculos", s.Admin, new { conceptoId = c, parteReferenciaId = parte, tipoOpcion = "original" })).Es(HttpStatusCode.Created);
        }

        await PublicarYAplicarAsync(e);
        var mostrador = await MostradorS2Async(e);

        var r = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ficha(s.C1), mostrador);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var alternativas = r.Cuerpo.GetProperty("alternativas").EnumerateArray().ToDictionary(a => a.GetProperty("conceptoId").GetString()!);
        Assert.True(alternativas[c2].GetProperty("enRed").GetProperty("hayEnOtrasSucursales").GetBoolean());
        Assert.True(alternativas[c2].GetProperty("enRed").TryGetProperty("fechaCorte", out _));
        Assert.False(alternativas.TryGetValue(c3, out var sinRed) && sinRed.TryGetProperty("enRed", out var x) && x.GetProperty("hayEnOtrasSucursales").GetBoolean());
        Assert.False(alternativas[c2].GetProperty("enRed").TryGetProperty("sucursales", out _));
        AssertSinDinero(alternativas[c2].GetProperty("enRed"));
    }

    // ---- el caso de uso con contratos falsos: lo que el contrato real nunca hace, para que AUT no dependa de ello ----

    private sealed class PermisosFalsos(params string[] concedidos) : IPermisos
    {
        public Task<ConjuntoDePermisos> DeLaSesionAsync(CancellationToken cancelacion) => throw new NotSupportedException();

        public Task<bool> TieneAsync(string permiso, CancellationToken cancelacion) => Task.FromResult(concedidos.Contains(permiso));
    }

    private sealed class RedFalsa(Func<IReadOnlyList<ExistenciaEnRedDeConcepto>> respuesta) : IExistenciaEnRed, IIntegracionOpcional<IExistenciaEnRed>
    {
        public int Llamadas { get; private set; }

        public Task<IReadOnlyList<ExistenciaEnRedDeConcepto>> ConsultarAsync(IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
        {
            Llamadas++;
            return Task.FromResult(respuesta());
        }

        public Task<IExistenciaEnRed?> ObtenerAsync(CancellationToken cancelacion) => Task.FromResult<IExistenciaEnRed?>(this);
    }

    private static readonly SesionActual Sesion = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Vecina, Guid.NewGuid(), false);

    private static SucursalConExistencia Fila(Guid sucursal, bool hay, decimal? cantidad, int minutos = 3) =>
        new(sucursal, "Sucursal ficticia", hay, cantidad, new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero).AddMinutes(-minutos), minutos, "vigente");

    [Fact(Timeout = 60_000)]
    public async Task AC_AUT_ER_4_aunque_el_contrato_devolviera_la_propia_sucursal_AUT_la_descarta_y_calcula_hay_solo_con_las_otras()
    {
        var concepto = Guid.NewGuid();
        var otra = Guid.NewGuid();
        var red = new RedFalsa(() => [new ExistenciaEnRedDeConcepto(concepto, "C", "N", true, [Fila(Vecina, true, 9m), Fila(otra, false, 0m)])]);
        var caso = new ExistenciaEnRedDeFicha(new PermisosFalsos(PermisosDeInventarios.ExistenciaConsultar), red);

        var r = await caso.ConsultarAsync(Sesion, [concepto], CancellationToken.None);

        var dto = Assert.Single(r!).Value;
        Assert.DoesNotContain(dto.Sucursales, s => s.SucursalId == Vecina);
        Assert.Equal(otra, Assert.Single(dto.Sucursales).SucursalId);
        Assert.False(dto.HayEnOtrasSucursales);
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_AUT_ER_2_la_cantidad_exacta_se_quita_si_falta_el_permiso_aunque_el_contrato_la_entregue_y_se_deja_si_lo_hay()
    {
        var concepto = Guid.NewGuid();
        var otra = Guid.NewGuid();
        var red = new RedFalsa(() => [new ExistenciaEnRedDeConcepto(concepto, "C", "N", true, [Fila(otra, true, 5m)])]);

        var sin = await new ExistenciaEnRedDeFicha(new PermisosFalsos(PermisosDeInventarios.ExistenciaConsultar), red).ConsultarAsync(Sesion, [concepto], CancellationToken.None);
        var con = await new ExistenciaEnRedDeFicha(new PermisosFalsos(PermisosDeInventarios.ExistenciaConsultar, PermisosDeInventarios.ExistenciaConsultarRedCantidad), red).ConsultarAsync(Sesion, [concepto], CancellationToken.None);

        Assert.Null(sin![concepto].Sucursales[0].Disponible);
        Assert.Equal(5m, con![concepto].Sucursales[0].Disponible);
        Assert.True(sin[concepto].HayEnOtrasSucursales);
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_AUT_ER_5_sin_permiso_o_con_el_contrato_fallando_devuelve_nulo_y_no_una_excepcion_y_se_pregunta_una_vez()
    {
        var concepto = Guid.NewGuid();
        var llamada = new RedFalsa(() => [new ExistenciaEnRedDeConcepto(concepto, "C", "N", true, [Fila(Guid.NewGuid(), true, 1m)])]);
        var sinPermiso = new ExistenciaEnRedDeFicha(new PermisosFalsos(), llamada);
        Assert.Null(await sinPermiso.ConsultarAsync(Sesion, [concepto], CancellationToken.None));
        Assert.Equal(0, llamada.Llamadas);

        var fallida = new RedFalsa(() => throw new InvalidOperationException("INV caído"));
        Assert.Null(await new ExistenciaEnRedDeFicha(new PermisosFalsos(PermisosDeInventarios.ExistenciaConsultar), fallida).ConsultarAsync(Sesion, [concepto], CancellationToken.None));
        Assert.Equal(1, fallida.Llamadas);

        using var cancelada = new CancellationTokenSource();
        await cancelada.CancelAsync();
        var cancelable = new RedFalsa(() => throw new OperationCanceledException());
        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => new ExistenciaEnRedDeFicha(new PermisosFalsos(PermisosDeInventarios.ExistenciaConsultar), cancelable).ConsultarAsync(Sesion, [concepto], cancelada.Token));
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_AUT_ER_6_hay_en_otras_sucursales_es_falso_si_todas_informan_cero_y_la_fecha_es_el_corte_mas_viejo()
    {
        var concepto = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var red = new RedFalsa(() => [new ExistenciaEnRedDeConcepto(concepto, "C", "N", true, [Fila(a, true, 2m, 5), Fila(b, true, 1m, 40)])]);
        var r = await new ExistenciaEnRedDeFicha(new PermisosFalsos(PermisosDeInventarios.ExistenciaConsultar), red).ConsultarAsync(Sesion, [concepto], CancellationToken.None);
        Assert.True(r![concepto].HayEnOtrasSucursales);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 11, 20, 0, TimeSpan.Zero), r[concepto].FechaCorte);

        var ceros = new RedFalsa(() => [new ExistenciaEnRedDeConcepto(concepto, "C", "N", true, [Fila(a, false, 0m), Fila(b, false, 0m)])]);
        var rc = await new ExistenciaEnRedDeFicha(new PermisosFalsos(PermisosDeInventarios.ExistenciaConsultar), ceros).ConsultarAsync(Sesion, [concepto], CancellationToken.None);
        Assert.False(rc![concepto].HayEnOtrasSucursales);
    }
}
