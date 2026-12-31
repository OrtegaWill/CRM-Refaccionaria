using Plataforma.Compartido.Rutas;
using Plataforma.Crm.Aplicacion;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Crm;

/// <summary>SPEC-CRM-001 §6.1 punto 5 y DEC-320 a (IT-1177): «Todos» no pide a las fuentes más filas de las que la página necesita.</summary>
public sealed class SeguimientoCombinadoPruebas
{
    private static readonly FiltroDeSeguimiento Filtro = new(VistaDeSeguimiento.Abiertos, new DateOnly(2026, 12, 28), 1, 30, null, null);

    private readonly FuenteFalsa primera = new("prueba.a", ("A-1", 1), ("A-2", 3), ("A-3", 5));
    private readonly FuenteFalsa segunda = new("prueba.b", ("B-1", 2), ("B-2", 4));

    [Theory]
    [InlineData(2147483647, 200)]
    [InlineData(6, 1)]
    public async Task DEC_320_a_mas_alla_del_final_solo_se_cuenta(int pagina, int tamano)
    {
        var (total, folios) = await PedirAsync(pagina, tamano);

        Assert.Empty(folios);
        Assert.Equal(5, total);
        Assert.Equal([(0, 0)], primera.Llamadas);
        Assert.Equal([(0, 0)], segunda.Llamadas);
    }

    [Fact]
    public async Task DEC_320_a_la_ultima_fila_de_la_mezcla_sigue_saliendo()
    {
        var (total, folios) = await PedirAsync(5, 1);

        Assert.Equal(["A-3"], folios);
        Assert.Equal(5, total);
    }

    [Fact]
    public async Task DEC_320_a_la_pagina_1_pide_una_sola_vez_a_cada_fuente()
    {
        var (total, folios) = await PedirAsync(1, 2);

        Assert.Equal(["A-1", "B-1"], folios);
        Assert.Equal(5, total);
        Assert.Equal([(0, 2)], primera.Llamadas);
        Assert.Equal([(0, 2)], segunda.Llamadas);
    }

    [Fact]
    public async Task DEC_320_a_una_pagina_intermedia_cuenta_y_luego_lee_hasta_su_ultima_fila()
    {
        var (total, folios) = await PedirAsync(2, 2);

        Assert.Equal(["A-2", "B-2"], folios);
        Assert.Equal(5, total);
        Assert.Equal([(0, 0), (0, 4)], primera.Llamadas);
        Assert.Equal([(0, 0), (0, 4)], segunda.Llamadas);
    }

    [Fact]
    public async Task DEC_320_a_el_corte_es_contra_la_suma_y_no_contra_una_fuente()
    {
        var (total, folios) = await PedirAsync(4, 1);

        Assert.Equal(["B-2"], folios);
        Assert.Equal(5, total);
    }

    [Fact]
    public async Task DEC_320_a_sin_filas_la_pagina_2_sale_vacia_con_total_cero()
    {
        var (total, filas) = await ConsultarSeguimiento.VariasFuentesAsync(
            [Disponible(new FuenteFalsa("prueba.a")), Disponible(new FuenteFalsa("prueba.b"))], Filtro, ParametrosDePagina.Normalizar(2, 50), CancellationToken.None);

        Assert.Empty(filas);
        Assert.Equal(0, total);
    }

    private static FuenteDisponible Disponible(FuenteFalsa fuente) => new(fuente, new AlcanceDeSeguimiento(Guid.NewGuid(), Guid.NewGuid(), null));

    private async Task<(int Total, IReadOnlyList<string> Folios)> PedirAsync(int pagina, int tamano)
    {
        var (total, filas) = await ConsultarSeguimiento.VariasFuentesAsync(
            [Disponible(primera), Disponible(segunda)], Filtro, ParametrosDePagina.Normalizar(pagina, tamano), CancellationToken.None);
        return (total, [.. filas.Select(f => f.Documento.Folio)]);
    }

    /// <summary>Anota cada <c>(saltar, tomar)</c>; con <c>tomar</c> = 0 devuelve solo el total, como pide el contrato.</summary>
    private sealed class FuenteFalsa(string tipo, params (string Folio, int Dia)[] filas) : IDocumentosPorSeguir
    {
        private readonly List<DocumentoPorSeguir> documentos =
            [.. filas.Select(f => new DocumentoPorSeguir(Guid.NewGuid(), f.Folio, Guid.NewGuid(), "Tercero ficticio", null, 1m, "MXN", new DateOnly(2027, 3, f.Dia), "abierta"))];

        public List<(int Saltar, int Tomar)> Llamadas { get; } = [];

        public string Modulo => "prueba";

        public string Tipo => tipo;

        public string Titulo => tipo;

        public string PermisoRequerido => "prueba.consultar";

        public string PermisoVerTodos => "prueba.consultar_todas";

        public Task<PaginaDeDocumentosPorSeguir> ListarAsync(AlcanceDeSeguimiento alcance, FiltroDeSeguimiento filtro, int saltar, int tomar, CancellationToken cancelacion)
        {
            Llamadas.Add((saltar, tomar));
            return Task.FromResult(new PaginaDeDocumentosPorSeguir(documentos.Count, [.. documentos.Skip(saltar).Take(tomar)]));
        }

        public Task<IReadOnlyDictionary<Guid, DocumentoPorSeguir>> ObtenerAsync(AlcanceDeSeguimiento alcance, IReadOnlyCollection<Guid> ids, CancellationToken cancelacion) =>
            throw new NotSupportedException();

        public Task<CierresDeDocumentos> CierresAsync(AlcanceDeSeguimiento alcance, PeriodoDeCierres periodo, CancellationToken cancelacion) => throw new NotSupportedException();
    }
}
