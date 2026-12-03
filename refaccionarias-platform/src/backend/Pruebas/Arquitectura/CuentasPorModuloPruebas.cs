using Plataforma.Anfitrion.Sucursal;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Arquitectura.Casos.ModuloNuevo;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// Las pruebas que cuentan rutas, permisos y migraciones ya no usan un total global: cada módulo declara lo suyo (IT-037, criterios 1 y 2). La regla corre sobre los
/// módulos reales (debe cumplir) y sobre un módulo de prueba que la viola a propósito (debe fallar).
/// </summary>
public sealed class CuentasPorModuloPruebas : IDisposable
{
    private static readonly string[] SoloNuevo = [ModuloNuevoDePrueba.Codigo];

    private readonly string _raiz = Directory.CreateTempSubdirectory("cuentas-").FullName;

    public CuentasPorModuloPruebas()
    {
        EscribirGuion(ModuloNuevoDePrueba.Guion);
    }

    public void Dispose() => Directory.Delete(_raiz, recursive: true);

    private void EscribirGuion(string contenido, string archivo = "0001_crea_cosa.sql")
    {
        var carpeta = Path.Combine(_raiz, ModuloNuevoDePrueba.Codigo);
        Directory.CreateDirectory(carpeta);
        File.WriteAllText(Path.Combine(carpeta, archivo), contenido);
    }

    private static IReadOnlyList<CuentasDelModulo> CuentasDelNuevo() =>
        CuentasDeLosModulos.Descubrir(typeof(CuentasPorModuloPruebas).Assembly, "Plataforma.Pruebas.Arquitectura.Casos.ModuloNuevo");

    private ResultadoRegla Evaluar(IReadOnlyList<IModulo> modulos, IReadOnlyList<CuentasDelModulo> cuentas) =>
        ReglasArquitectura.CuentasDeclaradas(modulos, cuentas, RutasDeLosModulos.De(modulos), _raiz);

    private static string Raiz => Path.Combine(ReglasArquitectura.RaizDePlataforma(), "database", "migrations");

    // ---- los módulos reales ----

    [Fact]
    public void AC_IT037_2_los_modulos_reales_declaran_rutas_permisos_y_migraciones_y_coinciden_con_lo_real()
    {
        var resultado = ReglasArquitectura.CuentasDeclaradas(ModulosDeSucursal.Todos, CuentasDeLosModulos.Reales, RutasDeLosModulos.De(ModulosDeSucursal.Todos), Raiz);

        Assert.True(resultado.Cumple, resultado.ToString());
    }

    [Fact]
    public void AC_IT037_2_la_regla_no_es_vacia_sobre_el_codigo_real_hay_rutas_permisos_y_migraciones_declarados()
    {
        var descubiertas = RutasDeLosModulos.De(ModulosDeSucursal.Todos).Select(r => r.ToString()).Distinct().Count();
        Assert.True(descubiertas > 0);
        Assert.Equal(descubiertas, CuentasDeLosModulos.Reales.Sum(c => c.Rutas));
        Assert.True(CuentasDeLosModulos.Reales.Sum(c => c.Migraciones.Count) >= 15);
        Assert.Equal(ModulosDeSucursal.Todos.Select(m => m.Declaracion.Codigo).Order(StringComparer.Ordinal), CuentasDeLosModulos.Reales.Select(c => c.Codigo));
    }

    // ---- criterio 1: un módulo nuevo se declara solo en su carpeta ----

    [Fact]
    public void AC_IT037_1_un_modulo_nuevo_con_una_ruta_un_permiso_y_una_migracion_cumple_declarando_solo_en_su_carpeta()
    {
        var cuentas = CuentasDelNuevo();

        Assert.Equal(SoloNuevo, cuentas.Select(c => c.Codigo));
        var resultado = Evaluar([new ModuloNuevoDePrueba()], cuentas);
        Assert.True(resultado.Cumple, resultado.ToString());
    }

    // ---- criterio 2: lo que las pruebas de conteo siguen detectando (mutaciones) ----

    [Fact]
    public void AC_IT037_2_una_ruta_sin_permiso_en_un_modulo_nuevo_hace_fallar_la_prueba()
    {
        var resultado = Evaluar([new ModuloNuevoDePrueba(rutaSinAcceso: true)], [new CuentasConRutas(3)]);

        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("/api/v1/nuevo/sin-permiso", StringComparison.Ordinal) && v.Contains("no declara su acceso", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT037_2_una_ruta_de_mas_o_de_menos_hace_fallar_la_prueba()
    {
        var deMas = Evaluar([new ModuloNuevoDePrueba(rutaDeMas: true)], CuentasDelNuevo());
        Assert.False(deMas.Cumple);
        Assert.Contains(deMas.Violaciones, v => v.Contains("declara 2 rutas y mapea 3", StringComparison.Ordinal));

        var deMenos = Evaluar([new ModuloNuevoDePrueba()], [new CuentasConRutas(3)]);
        Assert.False(deMenos.Cumple);
        Assert.Contains(deMenos.Violaciones, v => v.Contains("declara 3 rutas y mapea 2", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT037_2_un_modulo_sin_cuentas_o_una_ruta_sin_modulo_hace_fallar_la_prueba()
    {
        var sinCuentas = Evaluar([new ModuloNuevoDePrueba()], []);
        Assert.False(sinCuentas.Cumple);
        Assert.Contains(sinCuentas.Violaciones, v => v.Contains("'nuevo' no declara sus cuentas", StringComparison.Ordinal));

        var rutaHuerfana = new RutaDelModulo("fantasma", "GET", "/api/v1/fantasma/cosa", AccesoRuta.ConPermiso("fantasma.cosa.leer"), false);
        var sinModulo = ReglasArquitectura.CuentasDeclaradas([new ModuloNuevoDePrueba()], CuentasDelNuevo(), [rutaHuerfana], _raiz);
        Assert.False(sinModulo.Cumple);
        Assert.Contains(sinModulo.Violaciones, v => v.Contains("no pertenece a ningún módulo cargado", StringComparison.Ordinal));

        var cuentasHuerfanas = Evaluar([], CuentasDelNuevo());
        Assert.False(cuentasHuerfanas.Cumple);
        Assert.Contains(cuentasHuerfanas.Violaciones, v => v.Contains("no corresponden a ningún módulo cargado", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT037_2_una_escritura_sin_idempotencia_hace_fallar_la_prueba_salvo_que_el_modulo_la_declare_como_excepcion()
    {
        var sinIdempotencia = Evaluar([new ModuloNuevoDePrueba(escrituraSinIdempotencia: true)], CuentasDelNuevo());
        Assert.False(sinIdempotencia.Cumple);
        Assert.Contains(sinIdempotencia.Violaciones, v => v.Contains("POST /api/v1/nuevo/cosa", StringComparison.Ordinal) && v.Contains("Idempotency-Key", StringComparison.Ordinal));

        var declarada = Evaluar([new ModuloNuevoDePrueba(escrituraSinIdempotencia: true)], [new CuentasConExcepcion("POST /api/v1/nuevo/cosa")]);
        Assert.True(declarada.Cumple, declarada.ToString());

        var caducada = Evaluar([new ModuloNuevoDePrueba()], [new CuentasConExcepcion("POST /api/v1/nuevo/cosa")]);
        Assert.False(caducada.Cumple);
        Assert.Contains(caducada.Violaciones, v => v.Contains("ya no corresponde", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT037_2_un_permiso_de_mas_o_de_menos_hace_fallar_la_prueba()
    {
        var resultado = Evaluar([new ModuloNuevoDePrueba()], [new CuentasConPermisos(3)]);

        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("declara 3 permisos en sus cuentas y 2 en su declaración", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT037_2_una_migracion_editada_agregada_o_retirada_hace_fallar_la_prueba()
    {
        // Editada: la huella declarada ya no coincide con el guion.
        EscribirGuion(ModuloNuevoDePrueba.Guion + "-- editada\n");
        var editada = Evaluar([new ModuloNuevoDePrueba()], CuentasDelNuevo());
        Assert.False(editada.Cumple);
        Assert.Contains(editada.Violaciones, v => v.Contains("una agregada, retirada o editada", StringComparison.Ordinal));

        // Agregada.
        EscribirGuion(ModuloNuevoDePrueba.Guion);
        EscribirGuion("SELECT 1;\n", "0002_otra.sql");
        var agregada = Evaluar([new ModuloNuevoDePrueba()], CuentasDelNuevo());
        Assert.False(agregada.Cumple);

        // Retirada.
        File.Delete(Path.Combine(_raiz, ModuloNuevoDePrueba.Codigo, "0001_crea_cosa.sql"));
        File.Delete(Path.Combine(_raiz, ModuloNuevoDePrueba.Codigo, "0002_otra.sql"));
        var retirada = Evaluar([new ModuloNuevoDePrueba()], CuentasDelNuevo());
        Assert.False(retirada.Cumple);
    }

    [Fact]
    public void Cambiar_solo_los_saltos_de_linea_de_una_migracion_no_cuenta_como_edicion()
    {
        EscribirGuion(ModuloNuevoDePrueba.Guion.Replace("\n", "\r\n", StringComparison.Ordinal));

        var resultado = Evaluar([new ModuloNuevoDePrueba()], CuentasDelNuevo());

        Assert.True(resultado.Cumple, resultado.ToString());
    }

    // ---- cuentas estropeadas a propósito ----

    private sealed record CuentasConRutas(int Total) : CuentasDelModulo(ModuloNuevoDePrueba.Codigo, Total, 2, CuentasDelNuevo()[0].Migraciones);

    private sealed record CuentasConPermisos(int Total) : CuentasDelModulo(ModuloNuevoDePrueba.Codigo, 2, Total, CuentasDelNuevo()[0].Migraciones);

    private sealed record CuentasConExcepcion(string Excepcion) : CuentasDelModulo(ModuloNuevoDePrueba.Codigo, 2, 2, CuentasDelNuevo()[0].Migraciones, [Excepcion]);
}
