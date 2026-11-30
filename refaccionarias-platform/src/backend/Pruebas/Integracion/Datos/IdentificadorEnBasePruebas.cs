using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Configuracion;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Datos;

/// <summary>
/// El identificador global (ADR-004, ADR-014 D3) se guarda en BINARY(16) en orden de tiempo y el ORM lo
/// lee y escribe sin conversión manual. Criterios 5 y 6 de IT-003, contra MySQL 8.4 real.
/// </summary>
public sealed class IdentificadorEnBasePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed class Pieza
    {
        public Guid Id { get; set; }

        public string Nombre { get; set; } = string.Empty;
    }

    private sealed class ContextoDePrueba(DbContextOptions<ContextoDePrueba> opciones) : DbContext(opciones)
    {
        public DbSet<Pieza> Piezas => Set<Pieza>();

        protected override void OnModelCreating(ModelBuilder modelo) =>
            modelo.Entity<Pieza>(e =>
            {
                e.ToTable("piezas_prueba");
                e.HasKey(p => p.Id);
                e.Property(p => p.Id).ValueGeneratedNever();
                e.Property(p => p.Nombre).HasMaxLength(50);
            });
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task AC_IT003_5_mil_identificadores_se_ordenan_en_la_base_como_se_generaron_y_bin_to_uuid_coincide()
    {
        var cadena = CadenaConexionPlataforma.Normalizar(await MySql.CrearBaseVaciaAsync());
        await EjecutarAsync(cadena, "CREATE TABLE ids_prueba (id BINARY(16) NOT NULL PRIMARY KEY)");

        var generador = new GeneradorIdentificador(new RelojSistema());
        var generados = Enumerable.Range(0, 1000).Select(_ => generador.Nuevo()).ToList();

        await using (var conexion = new MySqlConnection(cadena))
        {
            await conexion.OpenAsync();
            foreach (var id in generados.OrderBy(_ => Random.Shared.Next()))
            {
                await using var comando = new MySqlCommand("INSERT INTO ids_prueba (id) VALUES (@id)", conexion);
                comando.Parameters.AddWithValue("@id", id);
                await comando.ExecuteNonQueryAsync();
            }
        }

        var leidos = new List<(Guid Id, string Texto)>();
        await using (var conexion = new MySqlConnection(cadena))
        {
            await conexion.OpenAsync();
            await using var lector = await new MySqlCommand("SELECT id, BIN_TO_UUID(id) FROM ids_prueba ORDER BY id", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                leidos.Add((lector.GetGuid(0), lector.GetString(1)));
            }
        }

        Assert.Equal(generados, leidos.Select(l => l.Id));
        Assert.Equal(generados.Select(g => g.ToString()), leidos.Select(l => l.Texto));
    }

    [Fact]
    public async Task AC_IT003_6_el_orm_guarda_y_lee_una_llave_guid_en_binary16_sin_conversion_manual()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        await EjecutarAsync(cadena, "CREATE TABLE piezas_prueba (Id BINARY(16) NOT NULL PRIMARY KEY, Nombre VARCHAR(50) NOT NULL)");

        var opciones = new DbContextOptionsBuilder<ContextoDePrueba>()
            .UseMySql(CadenaConexionPlataforma.Normalizar(cadena), new MySqlServerVersion(VersionMySql.Servidor))
            .Options;
        var id = new GeneradorIdentificador(new RelojSistema()).Nuevo();

        await using (var contexto = new ContextoDePrueba(opciones))
        {
            contexto.Piezas.Add(new Pieza { Id = id, Nombre = "Balata" });
            await contexto.SaveChangesAsync();
        }

        await using (var contexto = new ContextoDePrueba(opciones))
        {
            var leida = await contexto.Piezas.SingleAsync(p => p.Id == id);
            Assert.Equal("Balata", leida.Nombre);
        }

        // Por fuera del ORM: la columna guarda los 16 bytes del RFC 9562, no el texto.
        await using var conexion = new MySqlConnection(CadenaConexionPlataforma.Normalizar(cadena));
        await conexion.OpenAsync();
        var texto = (string?)await new MySqlCommand("SELECT BIN_TO_UUID(Id) FROM piezas_prueba", conexion).ExecuteScalarAsync();
        Assert.Equal(id.ToString(), texto);
        var longitud = Convert.ToInt32(await new MySqlCommand("SELECT LENGTH(Id) FROM piezas_prueba", conexion).ExecuteScalarAsync());
        Assert.Equal(16, longitud);
    }

    [Fact]
    public async Task AC_IT003_7_el_servidor_no_arranca_con_guidformat_char36_y_el_mensaje_nombra_la_opcion()
    {
        var cadena = await MySql.CrearBaseVaciaAsync() + ";GuidFormat=Char36";
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        });

        var ex = Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());
        Assert.Contains("GuidFormat", ex.ToString(), StringComparison.Ordinal);
    }
}
