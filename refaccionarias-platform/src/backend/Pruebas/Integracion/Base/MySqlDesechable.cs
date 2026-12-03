using MySqlConnector;
using Testcontainers.MySql;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// MySQL 8.4 desechable: un contenedor por ejecución de pruebas, compartido por todas las clases de la
/// colección <see cref="ColeccionMySql.Nombre"/>. Cada prueba pide su propia base vacía.
/// Requiere Docker en el equipo (D5). Imagen y contraseña no son secretos: el contenedor muere al terminar.
/// <para>
/// MySQL compartido (DEC-105): si existe la variable de entorno <see cref="VariableServidorCompartido"/> con la cadena de conexión
/// del administrador de un servidor ya levantado (el contenedor <c>plataforma-mysql-pruebas</c>), no se crea ningún contenedor: cada
/// corrida usa bases propias con un prefijo único y las borra al terminar. Sin la variable, todo sigue como antes (Testcontainers,
/// que es lo que usa la CI).
/// </para>
/// </summary>
public sealed class MySqlDesechable : IAsyncLifetime
{
    public const string Imagen = "mysql:8.4";

    /// <summary>Variable de entorno con la cadena de conexión del administrador del MySQL compartido de pruebas (DEC-105).</summary>
    public const string VariableServidorCompartido = "PLATAFORMA_MYSQL_PRUEBAS";

    private readonly string? _cadenaCompartida = Environment.GetEnvironmentVariable(VariableServidorCompartido) is { Length: > 0 } v ? v : null;
    private readonly string _prefijoDeCorrida = "pl_" + Guid.NewGuid().ToString("N")[..8] + "_";
    private readonly List<string> _basesCreadas = [];
    private readonly List<string> _cuentasCreadas = [];

    /// <summary>
    /// Las dos cuentas de cada base desechable (IT-055): <c>Operar</c> sin privilegios hasta que el servidor las concede al migrar, y <c>Migrar</c> con todo sobre su base.
    /// Con <c>PLATAFORMA_PRUEBAS_UNA_CUENTA</c> el arnés vuelve a una sola cuenta (para comparar tiempos).
    /// </summary>
    public sealed record CuentasDeBase(string Operar, string Migrar, string Usuario);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, CuentasDeBase> _cuentas = new();

    /// <summary>Las cuentas de la base a la que apunta una cadena de administrador creada por <see cref="CrearBaseVaciaAsync"/>; nulo si no hay.</summary>
    public CuentasDeBase? CuentasDe(string cadenaDeAdministrador)
    {
        var baseDatos = new MySqlConnectionStringBuilder(cadenaDeAdministrador).Database;
        return _cuentas.TryGetValue(baseDatos, out var cuentas) ? cuentas : null;
    }

    /// <summary>Verdadero si el arnés conecta el servidor con la cuenta de operar (por omisión).</summary>
    public static bool ConDosCuentas { get; } = Environment.GetEnvironmentVariable("PLATAFORMA_PRUEBAS_UNA_CUENTA") is not { Length: > 0 };

    private readonly MySqlContainer _contenedor = new MySqlBuilder(Imagen)
        .WithUsername("root")
        .WithPassword("pruebas-" + Guid.NewGuid().ToString("N"))
        // Poca memoria: el servidor de pruebas comparte máquina con otras ejecuciones y el sistema lo mataba por falta de memoria. El esquema de rendimiento
        // se queda encendido: las pruebas de bloqueos concurrentes lo consultan (data_lock_waits).
        // Datos desechables: no se espera al disco en cada escritura ni se crea un archivo por tabla. Con 111 tablas por base, la misma clase tarda la tercera parte (DEC-162, L45).
        .WithCommand(
            "--max-connections=1000", "--innodb-buffer-pool-size=256M", "--skip-log-bin", "--innodb-flush-method=nosync", "--innodb-flush-log-at-trx-commit=0",
            "--skip-innodb-doublewrite", "--innodb-file-per-table=OFF")
        .Build();

    public string Servidor => _cadenaCompartida is null ? _contenedor.Hostname : new MySqlConnectionStringBuilder(_cadenaCompartida).Server;

    public int Puerto => _cadenaCompartida is null ? _contenedor.GetMappedPublicPort(3306) : (int)new MySqlConnectionStringBuilder(_cadenaCompartida).Port;

    /// <summary>Verdadero si las pruebas usan el MySQL compartido en lugar de un contenedor propio (DEC-105).</summary>
    public bool UsaServidorCompartido => _cadenaCompartida is not null;

    /// <summary>Verdadero si la base ya trae la tabla de control de cada módulo del producto: una base migrada por completo.</summary>
    public static bool TieneTodasLasMigraciones(CuentasDeBase cuentas)
    {
        var modulos = Plataforma.Anfitrion.Sucursal.ModulosDeSucursal.DelProducto.Select(m => m.Declaracion.Codigo + "_migracion").ToHashSet(StringComparer.Ordinal);
        using var conexion = new MySqlConnection(cuentas.Migrar); // la de migrar conecta directo al servidor aunque la prueba apunte la cadena a un proxy
        conexion.Open();
        using var comando = new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name LIKE '%\\_migracion'", conexion);
        using var lector = comando.ExecuteReader();
        while (lector.Read())
        {
            _ = modulos.Remove(lector.GetString(0));
        }

        return modulos.Count == 0;
    }

    /// <summary>Concede ya, con la cuenta de migrar, los privilegios de la cuenta de operar sobre una base que la prueba migró por su cuenta. Devuelve cuántos concedió.</summary>
    public static int ConcederAhora(string cadenaDeAdministrador, CuentasDeBase cuentas)
    {
        using var migrar = new MySqlConnection(cuentas.Migrar);
        migrar.Open();
        using var operar = new MySqlConnection(new MySqlConnectionStringBuilder(cuentas.Operar) { Database = string.Empty }.ConnectionString);
        operar.Open();
        var baseDatos = new MySqlConnectionStringBuilder(cadenaDeAdministrador).Database;
        return Plataforma.Compartido.Datos.ConcesionDePrivilegios.ConcederAsync(
            migrar, operar, baseDatos, Plataforma.Anfitrion.Sucursal.Arranque.CuentasDeBaseDeDatos.Declaraciones,
            Plataforma.Anfitrion.Sucursal.ModulosDeSucursal.DelProducto.Select(m => m.Declaracion.Codigo), CancellationToken.None).GetAwaiter().GetResult().Concedidos;
    }

    /// <summary>
    /// Las tablas <c>prueba_*</c> son andamiaje de las pruebas, no del producto (no están en ninguna declaración): se conceden a la cuenta de operar, tabla por tabla, justo
    /// después de que la prueba las crea. Sin cuentas (una sola cuenta) no hace nada.
    /// </summary>
    public void ConcederTablasDePrueba(string cadenaDeAdministrador)
    {
        if (CuentasDe(cadenaDeAdministrador) is not { } cuentas)
        {
            return;
        }

        var baseDatos = new MySqlConnectionStringBuilder(cadenaDeAdministrador).Database;
        using var conexion = new MySqlConnection(cadenaDeAdministrador);
        conexion.Open();
        var tablas = new List<string>();
        using (var listar = new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name LIKE 'prueba\\_%'", conexion))
        using (var lector = listar.ExecuteReader())
        {
            while (lector.Read())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        foreach (var tabla in tablas)
        {
            using var conceder = new MySqlCommand($"GRANT SELECT, INSERT, UPDATE, DELETE ON `{baseDatos}`.`{tabla}` TO '{cuentas.Usuario}'@'%'", conexion);
            conceder.ExecuteNonQuery();
        }
    }

    public async Task InitializeAsync()
    {
        FabricaAnfitrion.Servidor = this;
        if (_cadenaCompartida is null)
        {
            await _contenedor.StartAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (_cadenaCompartida is null)
        {
            await _contenedor.DisposeAsync();
            return;
        }

        // Servidor compartido: se borran solo las bases de esta corrida (respaldo: cada prueba ya borró las suyas).
        await BorrarDesdeAsync(0);
    }

    /// <summary>Cuántas bases se han creado hasta ahora: la marca con la que una prueba borra después las suyas.</summary>
    public int Marca
    {
        get
        {
            lock (_basesCreadas)
            {
                return _basesCreadas.Count;
            }
        }
    }

    /// <summary>
    /// Borra las bases y las cuentas creadas desde <paramref name="marca"/> (DEC-162: cada prueba limpia lo suyo al terminar y una corrida interrumpida no llena el servidor).
    /// Las pruebas de una colección corren en serie. Un fallo al borrar no se propaga: lo reintenta el borrado final.
    /// </summary>
    public async Task BorrarDesdeAsync(int marca)
    {
        if (_cadenaCompartida is null)
        {
            return;
        }

        string[] bases;
        string[] cuentas;
        lock (_basesCreadas)
        {
            bases = [.. _basesCreadas.Skip(marca)];
            cuentas = bases.SelectMany(b => new[] { "op_" + b[^16..], "mg_" + b[^16..] }).Where(c => _cuentasCreadas.Contains(c)).ToArray();
        }

        if (bases.Length == 0)
        {
            return;
        }

        try
        {
            MySqlConnection.ClearAllPools();
            await using var conexion = new MySqlConnection(CadenaAdministrador);
            await conexion.OpenAsync();
            foreach (var nombre in bases)
            {
                await using var comando = new MySqlCommand($"DROP DATABASE IF EXISTS `{nombre}`", conexion);
                await comando.ExecuteNonQueryAsync();
                _cuentas.TryRemove(nombre, out _);
            }

            foreach (var cuenta in cuentas)
            {
                await using var comando = new MySqlCommand($"DROP USER IF EXISTS '{cuenta}'@'%'", conexion);
                await comando.ExecuteNonQueryAsync();
            }

            lock (_basesCreadas)
            {
                foreach (var nombre in bases)
                {
                    _basesCreadas.Remove(nombre);
                }

                foreach (var cuenta in cuentas)
                {
                    _cuentasCreadas.Remove(cuenta);
                }
            }
        }
        catch (MySqlException)
        {
            // Se queda en la lista y lo borra el borrado final.
        }
        catch (InvalidOperationException)
        {
        }
    }

    /// <summary>Cadena de conexión del usuario administrador, sin base.</summary>
    private string CadenaAdministrador =>
        new MySqlConnectionStringBuilder(_cadenaCompartida ?? _contenedor.GetConnectionString()) { Database = string.Empty }.ConnectionString;

    /// <summary>Crea una base vacía con nombre único y devuelve su cadena de conexión.</summary>
    public async Task<string> CrearBaseVaciaAsync()
    {
        var nombre = _prefijoDeCorrida + Guid.NewGuid().ToString("N")[..16];
        lock (_basesCreadas)
        {
            _basesCreadas.Add(nombre);
        }

        await using var conexion = new MySqlConnection(CadenaAdministrador);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand($"CREATE DATABASE `{nombre}` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci", conexion);
        await comando.ExecuteNonQueryAsync();
        if (ConDosCuentas)
        {
            await CrearCuentasAsync(conexion, nombre);
        }

        return new MySqlConnectionStringBuilder(CadenaAdministrador) { Database = nombre }.ConnectionString;
    }

    /// <summary>Crea las dos cuentas de la base, con contraseñas al azar que solo viven en esta corrida, y las registra para borrarlas con la base.</summary>
    private async Task CrearCuentasAsync(MySqlConnection administrador, string baseDatos)
    {
        var sufijo = baseDatos[^16..];
        var operar = "op_" + sufijo;
        var migrar = "mg_" + sufijo;
        var claveOperar = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        var claveMigrar = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        lock (_cuentasCreadas)
        {
            _cuentasCreadas.Add(operar);
            _cuentasCreadas.Add(migrar);
        }

        await using var comando = new MySqlCommand(
            $"CREATE USER '{operar}'@'%' IDENTIFIED BY '{claveOperar}'; CREATE USER '{migrar}'@'%' IDENTIFIED BY '{claveMigrar}'; GRANT ALL PRIVILEGES ON `{baseDatos}`.* TO '{migrar}'@'%' WITH GRANT OPTION",
            administrador);
        await comando.ExecuteNonQueryAsync();
        string Cadena(string usuario, string clave) => new MySqlConnectionStringBuilder(CadenaAdministrador) { Database = baseDatos, UserID = usuario, Password = clave }.ConnectionString;
        _cuentas[baseDatos] = new CuentasDeBase(Cadena(operar, claveOperar), Cadena(migrar, claveMigrar), operar);
    }

    /// <summary>Cadena hacia un puerto donde nadie escucha: simula la base caída.</summary>
    public static string CadenaBaseCaida() =>
        "Server=127.0.0.1;Port=1;Database=no_existe;User=nadie;Password=nada;Connection Timeout=2";
}

[CollectionDefinition(Nombre)]
public sealed class ColeccionMySql : ICollectionFixture<MySqlDesechable>
{
    public const string Nombre = "MySQL desechable";
}
