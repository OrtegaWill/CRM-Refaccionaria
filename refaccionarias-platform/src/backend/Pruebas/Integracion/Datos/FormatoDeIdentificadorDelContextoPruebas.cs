using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Datos;

/// <summary>
/// ADR-014 D3, L18 y L21 (IT-026, criterio 5): montar un contexto de datos sobre una conexión que no pide <c>GuidFormat=Binary16</c> falla de
/// inmediato con un mensaje claro y no deja fijado en el proceso un formato de identificador equivocado: las pruebas que siguen en el mismo
/// proceso guardan y leen sus identificadores como siempre.
/// </summary>
public sealed class FormatoDeIdentificadorDelContextoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed class Pieza
    {
        public Guid Id { get; set; }
    }

    private sealed class ContextoDePieza(DbContextOptions<ContextoDePieza> opciones) : DbContext(opciones)
    {
        public DbSet<Pieza> Piezas => Set<Pieza>();

        protected override void OnModelCreating(ModelBuilder modelo) =>
            modelo.Entity<Pieza>(e =>
            {
                e.ToTable("piezas_formato");
                e.HasKey(p => p.Id);
                e.Property(p => p.Id).ValueGeneratedNever();
            });
    }

    [Theory(Timeout = 60_000)]
    [InlineData("")]
    [InlineData("Server=localhost;Database=ficticia;User ID=ficticio;Password=ficticia")]
    [InlineData("Server=localhost;Database=ficticia;User ID=ficticio;Password=ficticia;GuidFormat=Char36")]
    public async Task AC_IT026_5_una_conexion_sin_Binary16_falla_de_inmediato_con_un_mensaje_que_nombra_la_opcion(string cadena)
    {
        await using var operacion = new ConexionOperacion(cadena);

        var ex = Assert.Throws<CadenaConexionInvalidaException>(operacion.ExigirFormatoDeIdentificador);
        Assert.Contains("GuidFormat=Binary16", ex.Message, StringComparison.Ordinal);

        var core = Assert.Throws<CadenaConexionInvalidaException>(() => Plataforma.Core.Infraestructura.Datos.ConfiguracionDeDatos.UsarLaOperacion(new DbContextOptionsBuilder(), operacion));
        var syn = Assert.Throws<CadenaConexionInvalidaException>(() => Plataforma.Sincronizacion.Infraestructura.Datos.ConfiguracionDeDatos.UsarLaOperacion(new DbContextOptionsBuilder(), operacion));
        Assert.Contains("GuidFormat=Binary16", core.Message, StringComparison.Ordinal);
        Assert.Contains("GuidFormat=Binary16", syn.Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT026_5_tras_el_fallo_de_un_contexto_el_resto_del_proceso_sigue_guardando_identificadores_en_Binary16()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        await using (var conexion = new MySqlConnection(CadenaConexionPlataforma.Normalizar(cadena)))
        {
            await conexion.OpenAsync();
            await new MySqlCommand("CREATE TABLE piezas_formato (Id BINARY(16) NOT NULL PRIMARY KEY)", conexion).ExecuteNonQueryAsync();
        }

        await using (var mala = new ConexionOperacion(string.Empty))
        {
            Assert.Throws<CadenaConexionInvalidaException>(() => Plataforma.Core.Infraestructura.Datos.ConfiguracionDeDatos.UsarLaOperacion(new DbContextOptionsBuilder(), mala));
        }

        await using var buena = new ConexionOperacion(CadenaConexionPlataforma.Normalizar(cadena));
        var opciones = new DbContextOptionsBuilder<ContextoDePieza>();
        _ = Plataforma.Core.Infraestructura.Datos.ConfiguracionDeDatos.UsarLaOperacion(opciones, buena);
        var id = Guid.CreateVersion7();
        await using (var contexto = new ContextoDePieza(opciones.Options))
        {
            var guardado = await buena.EjecutarAsync(
                async ct =>
                {
                    contexto.Piezas.Add(new Pieza { Id = id });
                    _ = await contexto.SaveChangesAsync(ct);
                    return Plataforma.Compartido.Resultado.Correcto();
                },
                CancellationToken.None);
            Assert.True(guardado.EsCorrecto);
        }

        await using var lectura = new MySqlConnection(CadenaConexionPlataforma.Normalizar(cadena));
        await lectura.OpenAsync();
        Assert.Equal(id.ToString(), (string?)await new MySqlCommand("SELECT BIN_TO_UUID(Id) FROM piezas_formato", lectura).ExecuteScalarAsync());
    }
}
