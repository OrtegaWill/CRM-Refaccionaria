using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Infraestructura;
using Plataforma.Core.Infraestructura.Datos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Datos;

/// <summary>
/// ADR-014 D2: una conexión y una transacción por operación, compartidas por los contextos de los módulos.
/// Criterios 4 y 5 de IT-004, contra MySQL 8.4 real, con dos módulos de prueba (dos contextos, dos tablas).
/// </summary>
public sealed class OperacionCompartidaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed class Nota
    {
        public Guid Id { get; set; }

        public string Texto { get; set; } = string.Empty;
    }

    private sealed class ContextoAlfa(DbContextOptions<ContextoAlfa> opciones) : DbContext(opciones)
    {
        public DbSet<Nota> Notas => Set<Nota>();

        protected override void OnModelCreating(ModelBuilder modelo) =>
            modelo.Entity<Nota>(e =>
            {
                e.ToTable("alfa_nota");
                e.HasKey(n => n.Id);
                e.Property(n => n.Id).ValueGeneratedNever();
                e.Property(n => n.Texto).HasMaxLength(50);
            });
    }

    private sealed class ContextoBeta(DbContextOptions<ContextoBeta> opciones) : DbContext(opciones)
    {
        public DbSet<Nota> Notas => Set<Nota>();

        protected override void OnModelCreating(ModelBuilder modelo) =>
            modelo.Entity<Nota>(e =>
            {
                e.ToTable("beta_nota");
                e.HasKey(n => n.Id);
                e.Property(n => n.Id).ValueGeneratedNever();
                e.Property(n => n.Texto).HasMaxLength(50);
            });
    }

    private static async Task<long> Contar(string cadena, string tabla)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        return Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM {tabla}", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Base nueva con las dos tablas de prueba y un contenedor de servicios con dos módulos que comparten la operación.</summary>
    private async Task<(ServiceProvider Servicios, string Cadena)> PrepararAsync()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        await using (var conexion = new MySqlConnection(cadena))
        {
            await conexion.OpenAsync();
            await new MySqlCommand(
                "CREATE TABLE alfa_nota (id BINARY(16) NOT NULL PRIMARY KEY, texto VARCHAR(50) NOT NULL);" +
                "CREATE TABLE beta_nota (id BINARY(16) NOT NULL PRIMARY KEY, texto VARCHAR(50) NOT NULL);",
                conexion).ExecuteNonQueryAsync();
        }

        // La cadena llega sin GuidFormat, como en producción: lo agrega el código al crear la operación.
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [ClavesConfiguracion.CadenaConexion] = cadena })
            .Build();
        var servicios = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuracion)
            .AgregarConexionDeOperacion()
            .AddDbContext<ContextoAlfa>((p, o) => o.UsarLaOperacion(p.GetRequiredService<IConexionOperacion>()))
            .AddDbContext<ContextoBeta>((p, o) => o.UsarLaOperacion(p.GetRequiredService<IConexionOperacion>()))
            .BuildServiceProvider();
        return (servicios, cadena);
    }

    [Fact]
    public async Task AC_IT004_4_dos_contextos_en_la_misma_operacion_confirman_juntos_sobre_una_sola_conexion()
    {
        var (servicios, cadena) = await PrepararAsync();
        await using var _ = servicios;
        await using var alcance = servicios.CreateAsyncScope();
        var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();
        var alfa = alcance.ServiceProvider.GetRequiredService<ContextoAlfa>();
        var beta = alcance.ServiceProvider.GetRequiredService<ContextoBeta>();

        Assert.Same(operacion.Conexion, alfa.Database.GetDbConnection());
        Assert.Same(operacion.Conexion, beta.Database.GetDbConnection());

        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                alfa.Notas.Add(new Nota { Id = Guid.NewGuid(), Texto = "uno" });
                await alfa.SaveChangesAsync(ct);
                beta.Notas.Add(new Nota { Id = Guid.NewGuid(), Texto = "dos" });
                await beta.SaveChangesAsync(ct);

                // Dentro de la operación, un contexto ve lo que escribió el otro, aunque aún no se confirme.
                Assert.Equal(0, await Contar(cadena, "alfa_nota"));
                Assert.Equal("uno", (await alfa.Notas.SingleAsync(ct)).Texto);
                return Resultado.Correcto();
            },
            CancellationToken.None);

        Assert.True(resultado.EsCorrecto);
        Assert.Equal(1, await Contar(cadena, "alfa_nota"));
        Assert.Equal(1, await Contar(cadena, "beta_nota"));
        Assert.Null(operacion.Transaccion);
    }

    [Fact]
    public async Task AC_IT004_4_si_el_segundo_contexto_falla_no_queda_ninguna_fila_del_primero()
    {
        var (servicios, cadena) = await PrepararAsync();
        await using var _ = servicios;
        await using var alcance = servicios.CreateAsyncScope();
        var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();
        var alfa = alcance.ServiceProvider.GetRequiredService<ContextoAlfa>();
        var beta = alcance.ServiceProvider.GetRequiredService<ContextoBeta>();
        var repetido = Guid.NewGuid();

        await Assert.ThrowsAsync<DbUpdateException>(() => operacion.EjecutarAsync(
            async ct =>
            {
                alfa.Notas.Add(new Nota { Id = Guid.NewGuid(), Texto = "uno" });
                await alfa.SaveChangesAsync(ct);
                beta.Notas.Add(new Nota { Id = repetido, Texto = "dos" });
                await beta.SaveChangesAsync(ct);

                // El segundo contexto choca con una fila que ya escribió en esta misma operación.
                var constructorOpciones = new DbContextOptionsBuilder<ContextoBeta>();
                constructorOpciones.UsarLaOperacion(operacion);
                using var otro = new ContextoBeta(constructorOpciones.Options);
                otro.Notas.Add(new Nota { Id = repetido, Texto = "dos otra vez" });
                await otro.SaveChangesAsync(ct);
                return Resultado.Correcto();
            },
            CancellationToken.None));

        Assert.Equal(0, await Contar(cadena, "alfa_nota"));
        Assert.Equal(0, await Contar(cadena, "beta_nota"));
        Assert.Null(operacion.Transaccion);
    }

    [Fact]
    public async Task AC_IT004_4_un_resultado_fallido_revierte_lo_escrito_por_los_dos_contextos()
    {
        var (servicios, cadena) = await PrepararAsync();
        await using var _ = servicios;
        await using var alcance = servicios.CreateAsyncScope();
        var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();
        var alfa = alcance.ServiceProvider.GetRequiredService<ContextoAlfa>();
        var beta = alcance.ServiceProvider.GetRequiredService<ContextoBeta>();

        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                alfa.Notas.Add(new Nota { Id = Guid.NewGuid(), Texto = "uno" });
                await alfa.SaveChangesAsync(ct);
                beta.Notas.Add(new Nota { Id = Guid.NewGuid(), Texto = "dos" });
                await beta.SaveChangesAsync(ct);
                return Resultado.Fallo(new ErrorRegla("prueba.regla", "Una regla se incumplió después de escribir."));
            },
            CancellationToken.None);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal(0, await Contar(cadena, "alfa_nota"));
        Assert.Equal(0, await Contar(cadena, "beta_nota"));
    }

    [Fact]
    public async Task Una_escritura_fuera_de_la_operacion_se_rechaza()
    {
        var (servicios, cadena) = await PrepararAsync();
        await using var _ = servicios;
        await using var alcance = servicios.CreateAsyncScope();
        var alfa = alcance.ServiceProvider.GetRequiredService<ContextoAlfa>();

        alfa.Notas.Add(new Nota { Id = Guid.NewGuid(), Texto = "suelta" });
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => alfa.SaveChangesAsync());

        Assert.Contains("operación", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, await Contar(cadena, "alfa_nota"));
    }

    [Fact]
    public async Task Una_operacion_dentro_de_otra_se_une_a_la_transaccion_y_decide_la_exterior()
    {
        var (servicios, cadena) = await PrepararAsync();
        await using var _ = servicios;
        await using var alcance = servicios.CreateAsyncScope();
        var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();
        var alfa = alcance.ServiceProvider.GetRequiredService<ContextoAlfa>();

        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                var interna = await operacion.EjecutarAsync(
                    async ct2 =>
                    {
                        alfa.Notas.Add(new Nota { Id = Guid.NewGuid(), Texto = "interna" });
                        await alfa.SaveChangesAsync(ct2);
                        return Resultado.Correcto();
                    },
                    ct);
                Assert.True(interna.EsCorrecto);
                return Resultado.Fallo(new ErrorRegla("prueba.regla", "La exterior decide."));
            },
            CancellationToken.None);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal(0, await Contar(cadena, "alfa_nota"));
    }

    [Fact]
    public async Task AC_IT004_5_la_conexion_de_la_operacion_usa_binary16_aunque_la_configuracion_no_lo_diga()
    {
        var (servicios, cadena) = await PrepararAsync();
        Assert.DoesNotContain("GuidFormat", cadena, StringComparison.OrdinalIgnoreCase);
        await using var _ = servicios;
        await using var alcance = servicios.CreateAsyncScope();
        var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();

        Assert.Equal(MySqlGuidFormat.Binary16, new MySqlConnectionStringBuilder(operacion.Conexion.ConnectionString).GuidFormat);

        // El identificador viaja como los 16 bytes del RFC 9562, no como texto.
        var alfa = alcance.ServiceProvider.GetRequiredService<ContextoAlfa>();
        var id = new GeneradorIdentificador(new RelojSistema()).Nuevo();
        await operacion.EjecutarAsync(
            async ct =>
            {
                alfa.Notas.Add(new Nota { Id = id, Texto = "x" });
                await alfa.SaveChangesAsync(ct);
                return Resultado.Correcto();
            },
            CancellationToken.None);
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        var hex = (string?)await new MySqlCommand("SELECT HEX(id) FROM alfa_nota", conexion).ExecuteScalarAsync();
        Assert.Equal(id.ToString("N").ToUpperInvariant(), hex);
    }

    [Fact]
    public async Task AC_IT004_5_el_contexto_real_de_core_usa_la_cadena_normalizada()
    {
        using var fabrica = await CrearAnfitrionAsync();
        using var cliente = fabrica.CreateClient();
        await using var alcance = fabrica.Services.CreateAsyncScope();

        var contexto = alcance.ServiceProvider.GetRequiredService<CoreContexto>();
        var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();

        Assert.Same(operacion.Conexion, contexto.Database.GetDbConnection());
        Assert.Equal(MySqlGuidFormat.Binary16, new MySqlConnectionStringBuilder(contexto.Database.GetDbConnection().ConnectionString).GuidFormat);

        // Prueba de comportamiento, no solo de texto: un Guid enviado por la conexión del contexto llega como 16 bytes en orden RFC.
        var id = new GeneradorIdentificador(new RelojSistema()).Nuevo();
        await contexto.Database.OpenConnectionAsync();
        await using var comando = contexto.Database.GetDbConnection().CreateCommand();
        comando.CommandText = "SELECT HEX(@id)";
        var parametro = comando.CreateParameter();
        parametro.ParameterName = "@id";
        parametro.Value = id;
        comando.Parameters.Add(parametro);
        Assert.Equal(id.ToString("N").ToUpperInvariant(), (string?)await comando.ExecuteScalarAsync());
    }
}
