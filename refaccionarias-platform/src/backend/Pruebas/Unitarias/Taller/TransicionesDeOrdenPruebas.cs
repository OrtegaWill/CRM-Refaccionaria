using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>
/// AC-TAL-03, BR-TAL-002 (SPEC-TAL-001, modelo común B): <c>Orden.CambiarEstado</c> acepta exactamente las 21 filas de la tabla B (24 pares, porque la fila 19 sale de cuatro estados)
/// y responde <c>tal.orden.transicion_invalida</c> con <c>estado</c> y <c>destino</c> en todas las demás. La tabla de aquí es literal de la prueba (L4), copiada del documento.
/// </summary>
public sealed class TransicionesDeOrdenPruebas
{
    private static readonly string[] Estados =
    [
        "recibida", "en_diagnostico", "presupuestada", "autorizada", "rechazada", "en_espera_refaccion", "en_proceso", "en_control_calidad", "terminada", "lista_entrega", "entregada", "cancelada",
    ];

    /// <summary>Fila de la tabla B → pares (de, a). Una cadena vacía es «sin estado».</summary>
    private static readonly (int Fila, string De, string A)[] TablaB =
    [
        (1, "", "recibida"), (2, "recibida", "en_diagnostico"), (3, "en_diagnostico", "presupuestada"), (4, "recibida", "presupuestada"), (5, "presupuestada", "autorizada"),
        (6, "presupuestada", "rechazada"), (7, "rechazada", "presupuestada"), (8, "autorizada", "en_espera_refaccion"), (9, "autorizada", "en_proceso"), (10, "en_proceso", "en_espera_refaccion"),
        (11, "en_espera_refaccion", "en_proceso"), (12, "en_proceso", "en_control_calidad"), (13, "en_control_calidad", "en_proceso"), (14, "en_control_calidad", "terminada"),
        (15, "rechazada", "terminada"), (16, "terminada", "lista_entrega"), (17, "lista_entrega", "terminada"), (18, "lista_entrega", "entregada"),
        (19, "recibida", "cancelada"), (19, "en_diagnostico", "cancelada"), (19, "presupuestada", "cancelada"), (19, "autorizada", "cancelada"),
        (20, "en_espera_refaccion", "cancelada"), (21, "en_proceso", "cancelada"),
    ];

    private static readonly DateTime Ahora = new(2026, 12, 6, 10, 30, 0, DateTimeKind.Utc);

    private static ContextoDeCambio Contexto(string? nota = null) => new(Guid.Parse("00000000-0000-7000-8000-0000000000a1"), Guid.Parse("00000000-0000-7000-8000-0000000000b1"), Ahora, nota);

    private static Orden OrdenEn(string de) => de.Length == 0 ? Orden.Nueva() : Orden.Rehidratar(de, Ahora.AddHours(-1), 4);

    public static TheoryData<string, string> TodosLosPares()
    {
        var datos = new TheoryData<string, string>();
        foreach (var de in new[] { "" }.Concat(Estados))
        {
            foreach (var a in Estados)
            {
                datos.Add(de, a);
            }
        }

        return datos;
    }

    [Fact]
    public void AC_TAL_03_la_tabla_b_tiene_21_filas_y_24_pares_y_el_dominio_tiene_los_mismos()
    {
        Assert.Equal(21, TablaB.Select(f => f.Fila).Distinct().Count());
        Assert.Equal(24, TablaB.Length);
        Assert.Equal(24, TransicionesDeOrden.Cantidad);
        Assert.Equal(Estados, EstadosDeOrden.Todos);
    }

    [Theory]
    [MemberData(nameof(TodosLosPares))]
    public void AC_TAL_03_cambiar_estado_acepta_exactamente_los_pares_de_la_tabla_b(string de, string a)
    {
        var enTabla = TablaB.Any(f => f.De == de && f.A == a);
        var orden = OrdenEn(de);

        var resultado = orden.CambiarEstado(a, "prueba", Contexto());

        Assert.Equal(enTabla, resultado.EsCorrecto);
        if (enTabla)
        {
            Assert.Equal(a, orden.Estado);
            Assert.Equal(Ahora, orden.EstadoDesde);
            var evento = Assert.Single(orden.Eventos);
            Assert.Equal((de.Length == 0 ? null : de, a), (evento.EstadoAnterior, evento.EstadoNuevo));
        }
        else
        {
            Assert.Equal("tal.orden.transicion_invalida", resultado.Error!.Codigo);
            Assert.Equal(de.Length == 0 ? null : de, orden.Estado);
            Assert.Empty(orden.Eventos);
        }
    }

    [Fact]
    public void AC_TAL_03_el_error_lleva_estado_y_destino_al_nivel_del_error_en_camelCase()
    {
        var resultado = OrdenEn("en_diagnostico").CambiarEstado("en_control_calidad", "prueba", Contexto());

        Assert.Equal("tal.orden.transicion_invalida", resultado.Error!.Codigo);
        Assert.Equal("enDiagnostico", resultado.Error.Datos!["estado"]);
        Assert.Equal("enControlCalidad", resultado.Error.Datos["destino"]);
        var sinEstado = Orden.Nueva().CambiarEstado("autorizada", "prueba", Contexto());
        Assert.Null(sinEstado.Error!.Datos!["estado"]);
        Assert.Equal("autorizada", sinEstado.Error.Datos["destino"]);
    }

    [Theory]
    [InlineData("entregada")]
    [InlineData("cancelada")]
    public void AC_TAL_03_entregada_y_cancelada_no_tienen_salida(string final)
    {
        Assert.True(EstadosDeOrden.EsFinal(final));
        Assert.All(Estados, destino => Assert.False(OrdenEn(final).CambiarEstado(destino, "prueba", Contexto()).EsCorrecto, $"{final} → {destino}"));
        Assert.All(Estados.Except(["entregada", "cancelada"]), abierta => Assert.False(EstadosDeOrden.EsFinal(abierta)));
    }

    [Fact]
    public void BR_TAL_002_un_destino_que_no_es_un_estado_tampoco_cambia_nada()
    {
        var orden = OrdenEn("recibida");

        var resultado = orden.CambiarEstado("inventado", "prueba", Contexto());

        Assert.Equal("tal.orden.transicion_invalida", resultado.Error!.Codigo);
        Assert.Equal("recibida", orden.Estado);
    }

    [Fact]
    public void BR_TAL_002_dos_cambios_en_una_transaccion_dejan_dos_renglones_consecutivos_en_orden()
    {
        // Filas 14 y 16: el cierre técnico y «lista para entrega» van en la misma transacción.
        var orden = OrdenEn("en_control_calidad");

        Assert.True(orden.CambiarEstado("terminada", "cierre_tecnico", Contexto("cerrada")).EsCorrecto);
        Assert.True(orden.CambiarEstado("lista_entrega", "cierre_tecnico", Contexto()).EsCorrecto);

        Assert.Equal([5, 6], orden.Eventos.Select(e => e.Numero));
        Assert.Equal([("en_control_calidad", "terminada"), ("terminada", "lista_entrega")], orden.Eventos.Select(e => (e.EstadoAnterior!, e.EstadoNuevo!)));
        Assert.Equal("cerrada", orden.Eventos[0].Nota);
        Assert.Equal(Guid.Parse("00000000-0000-7000-8000-0000000000a1"), orden.Eventos[0].UsuarioId);
    }

    [Fact]
    public void BR_TAL_002_una_operacion_que_no_cambia_el_estado_tambien_deja_su_renglon()
    {
        var orden = OrdenEn("recibida");

        orden.Registrar("editar_recepcion", Contexto());

        var evento = Assert.Single(orden.Eventos);
        Assert.Equal((5, "editar_recepcion", (string?)null, (string?)null), (evento.Numero, evento.Accion, evento.EstadoAnterior, evento.EstadoNuevo));
        Assert.Equal("recibida", orden.Estado);
    }
}
