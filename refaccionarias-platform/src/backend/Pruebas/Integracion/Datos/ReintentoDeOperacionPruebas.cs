using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Infraestructura.Datos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Datos;

/// <summary>
/// IT-036, SPEC-SYN-002 §13.1 y DEC-139, contra MySQL real y sin la aplicación: la operación avisa a sus participantes justo antes de confirmar, y el reintento repite la
/// operación completa, con estado limpio, solo si quien reintenta es el dueño externo de la transacción.
/// </summary>
public sealed class ReintentoDeOperacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Retenida = Guid.Parse("00000000-0000-7000-8000-0000000b0001");

    private sealed class Nota
    {
        public Guid Id { get; set; }

        public string Texto { get; set; } = string.Empty;
    }

    private sealed class ContextoDeNotas(DbContextOptions<ContextoDeNotas> opciones) : DbContext(opciones)
    {
        public DbSet<Nota> Notas => Set<Nota>();

        protected override void OnModelCreating(ModelBuilder modelo) =>
            modelo.Entity<Nota>(e =>
            {
                e.ToTable("reintento_nota");
                e.HasKey(n => n.Id);
                e.Property(n => n.Id).ValueGeneratedNever();
                e.Property(n => n.Texto).HasMaxLength(50);
            });
    }

    private sealed class Participante(Func<Guid, Task>? antes = null) : IParticipanteDeOperacion
    {
        public List<string> Llamadas { get; } = [];

        public async Task AntesDeConfirmarAsync(Guid operacionId, CancellationToken cancelacion)
        {
            Llamadas.Add("antes:" + operacionId);
            if (antes is not null)
            {
                await antes(operacionId);
            }
        }

        public void AlTerminar(bool confirmada) => Llamadas.Add("termina:" + confirmada);
    }

    private async Task<(ServiceProvider Servicios, string Cadena)> PrepararAsync(Action<IServiceCollection>? ajustar = null)
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        await EjecutarAsync(cadena, "CREATE TABLE reintento_nota (id BINARY(16) NOT NULL PRIMARY KEY, texto VARCHAR(50) NOT NULL)");
        await EjecutarAsync(cadena, $"INSERT INTO reintento_nota (id, texto) VALUES (UUID_TO_BIN('{Retenida}'), 'retenida')");
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [ClavesConfiguracion.CadenaConexion] = cadena }).Build();
        var servicios = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuracion)
            .AgregarConexionDeOperacion()
            .AddDbContext<ContextoDeNotas>((p, o) => o.UsarLaOperacion(p.GetRequiredService<IConexionOperacion>()));
        ajustar?.Invoke(servicios);
        return (servicios.BuildServiceProvider(), cadena);
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
    }

    private static async Task<long> ContarAsync(string cadena, string condicion)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        return Convert.ToInt64(await new MySqlCommand("SELECT COUNT(*) FROM reintento_nota WHERE " + condicion, conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Otra conexión retiene la nota de referencia hasta que se suelte.</summary>
    private static async Task<MySqlConnection> RetenerAsync(string cadena)
    {
        var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        _ = await new MySqlCommand("START TRANSACTION", conexion).ExecuteNonQueryAsync();
        _ = await new MySqlCommand($"SELECT id FROM reintento_nota WHERE id = UUID_TO_BIN('{Retenida}') FOR UPDATE", conexion).ExecuteScalarAsync();
        return conexion;
    }

    /// <summary>El trabajo de una operación: agrega una nota por el ORM (sin guardar todavía), choca con la fila retenida (espera de un segundo) y guarda.</summary>
    private static async Task<Resultado> TrabajoAsync(IServiceProvider alcance, CancellationToken cancelacion)
    {
        var sql = alcance.GetRequiredService<ComandosSql>();
        var notas = alcance.GetRequiredService<ContextoDeNotas>();
        _ = await sql.EjecutarAsync("SET SESSION innodb_lock_wait_timeout = 1", cancelacion);
        notas.Notas.Add(new Nota { Id = Guid.NewGuid(), Texto = "efecto" });
        _ = await sql.EjecutarAsync("UPDATE reintento_nota SET texto = 'tocada' WHERE id = @id", cancelacion, ("@id", Retenida));
        _ = await notas.SaveChangesAsync(cancelacion);
        return Resultado.Correcto();
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_IT036_3_el_reintento_repite_la_operacion_completa_con_los_contextos_de_datos_limpios_y_el_efecto_queda_una_sola_vez()
    {
        var (servicios, cadena) = await PrepararAsync();
        await using var _servicios = servicios;
        await using var alcance = servicios.CreateAsyncScope();
        var s = alcance.ServiceProvider;
        var operacion = s.GetRequiredService<IConexionOperacion>();
        var usuario = Guid.NewGuid();
        operacion.Auditoria.UsuarioId = usuario;
        operacion.Auditoria.Correlacion = "corr-inicial";
        operacion.Auditoria.AutorizacionId = null;
        var retenida = await RetenerAsync(cadena);
        var intentos = 0;
        var operaciones = new List<Guid?>();

        var resultado = await ReintentoDeOperacion.EjecutarAsync(
            operacion,
            "prueba",
            async (numero, ct) =>
            {
                intentos++;
                if (numero == 2)
                {
                    // El primer intento ya falló por la espera agotada: se suelta la fila para que este termine.
                    _ = await new MySqlCommand("ROLLBACK", retenida).ExecuteNonQueryAsync(CancellationToken.None);
                    Assert.Null(operacion.Auditoria.AutorizacionId);
                    Assert.Equal(usuario, operacion.Auditoria.UsuarioId);
                    Assert.Null(operacion.Auditoria.DispositivoId);
                    Assert.Null(operacion.Auditoria.EmpresaId);
                    Assert.Null(operacion.Auditoria.SucursalId);
                    Assert.Equal("corr-inicial", operacion.Auditoria.Correlacion);
                }

                return await operacion.EjecutarAsync(
                    async c =>
                    {
                        operaciones.Add(operacion.OperacionId);

                        // Lo que un intento anota para la bitácora no llega al siguiente.
                        // Todo el contexto de auditoría vuelve al de antes del primer intento.
                        operacion.Auditoria.AutorizacionId = Guid.NewGuid();
                        if (intentos == 1)
                        {
                            operacion.Auditoria.UsuarioId = Guid.NewGuid();
                            operacion.Auditoria.DispositivoId = Guid.NewGuid();
                            operacion.Auditoria.EmpresaId = Guid.NewGuid();
                            operacion.Auditoria.SucursalId = Guid.NewGuid();
                            operacion.Auditoria.Correlacion = "corr-del-intento";
                        }

                        return await TrabajoAsync(s, c);
                    },
                    ct);
            },
            null,
            CancellationToken.None);
        await retenida.DisposeAsync();

        Assert.True(resultado.EsCorrecto);
        Assert.Equal(2, intentos);
        Assert.Equal(1, await ContarAsync(cadena, "texto = 'efecto'"));
        Assert.Equal(1, await ContarAsync(cadena, "texto = 'tocada'"));

        // Cada intento es otra operación: otro identificador.
        Assert.Equal(2, operaciones.Distinct().Count());
        Assert.DoesNotContain(null, operaciones);
        Assert.Null(operacion.OperacionId);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_IT036_3_el_reintento_tiene_tope_solo_lo_hace_el_dueno_externo_de_la_transaccion_y_se_puede_vetar()
    {
        var (servicios, cadena) = await PrepararAsync();
        await using var _servicios = servicios;
        var retenida = await RetenerAsync(cadena);
        try
        {
            // Tope: la fila nunca se suelta; tres intentos y el error de la base sube.
            await using (var alcance = servicios.CreateAsyncScope())
            {
                var s = alcance.ServiceProvider;
                var intentos = 0;
                var error = await Assert.ThrowsAnyAsync<Exception>(() => ReintentoDeOperacion.EjecutarAsync(
                    s.GetRequiredService<IConexionOperacion>(),
                    "prueba",
                    (_, ct) =>
                    {
                        intentos++;
                        return s.GetRequiredService<IConexionOperacion>().EjecutarAsync(c => TrabajoAsync(s, c), ct);
                    },
                    null,
                    CancellationToken.None));
                Assert.True(ErroresDeBloqueo.Es(error));
                Assert.Equal(3, intentos);
            }

            // Veto: quien llama dice que ya no puede repetirse (su respuesta ya salió) y no se repite.
            await using (var alcance = servicios.CreateAsyncScope())
            {
                var s = alcance.ServiceProvider;
                var intentos = 0;
                _ = await Assert.ThrowsAnyAsync<Exception>(() => ReintentoDeOperacion.EjecutarAsync(
                    s.GetRequiredService<IConexionOperacion>(),
                    "prueba",
                    (_, ct) =>
                    {
                        intentos++;
                        return s.GetRequiredService<IConexionOperacion>().EjecutarAsync(c => TrabajoAsync(s, c), ct);
                    },
                    () => false,
                    CancellationToken.None));
                Assert.Equal(1, intentos);
            }

            // Anidado: dentro de la transacción de otro no se reintenta; el error sube a su dueño, que es quien repite todo (y aquí agota sus tres intentos).
            await using (var alcance = servicios.CreateAsyncScope())
            {
                var s = alcance.ServiceProvider;
                var operacion = s.GetRequiredService<IConexionOperacion>();
                var externos = 0;
                var internos = 0;
                _ = await Assert.ThrowsAnyAsync<Exception>(() => ReintentoDeOperacion.EjecutarAsync(
                    operacion,
                    "externa",
                    (_, ct) =>
                    {
                        externos++;
                        return operacion.EjecutarAsync(
                            c => ReintentoDeOperacion.EjecutarAsync(
                                operacion,
                                "interna",
                                (_, c2) =>
                                {
                                    internos++;
                                    return operacion.EjecutarAsync(c3 => TrabajoAsync(s, c3), c2);
                                },
                                null,
                                c),
                            ct);
                    },
                    null,
                    CancellationToken.None));
                Assert.Equal(3, externos);
                Assert.Equal(3, internos);
            }
        }
        finally
        {
            _ = await new MySqlCommand("ROLLBACK", retenida).ExecuteNonQueryAsync(CancellationToken.None);
            await retenida.DisposeAsync();
        }

        Assert.Equal(0, await ContarAsync(cadena, "texto <> 'retenida'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_IT040_1_otra_peticion_gano_se_repite_con_el_mismo_tope_y_cualquier_otro_error_no_se_repite()
    {
        var (servicios, _) = await PrepararAsync();
        await using (servicios)
        {
            await using var alcance = servicios.CreateAsyncScope();
            var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();

            var vueltas = 0;
            var valor = await ReintentoDeOperacion.EjecutarAsync(
                operacion, "prueba", (numero, _) => ++vueltas == 1 ? throw new OperacionGanadaPorOtraException() : Task.FromResult(numero), null, CancellationToken.None);
            Assert.Equal((2, 2), (vueltas, valor));

            var siempre = 0;
            _ = await Assert.ThrowsAsync<OperacionGanadaPorOtraException>(() => ReintentoDeOperacion.EjecutarAsync<int>(
                operacion, "prueba", (_, _) => throw new OperacionGanadaPorOtraException("de nuevo" + (siempre++).ToString(System.Globalization.CultureInfo.InvariantCulture)), null, CancellationToken.None));
            Assert.Equal(ReintentoDeOperacion.Intentos, siempre);

            var otros = 0;
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => ReintentoDeOperacion.EjecutarAsync<int>(
                operacion, "prueba", (_, _) => { otros++; throw new InvalidOperationException("llave repetida cualquiera"); }, null, CancellationToken.None));
            Assert.Equal(1, otros);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_IT036_4_la_operacion_llama_a_sus_participantes_justo_antes_de_confirmar_y_no_admite_ninguno_fuera_de_ella_ni_cuando_ya_confirma()
    {
        var (servicios, cadena) = await PrepararAsync();
        await using var _servicios = servicios;
        await using var alcance = servicios.CreateAsyncScope();
        var s = alcance.ServiceProvider;
        var operacion = s.GetRequiredService<IConexionOperacion>();
        var sql = s.GetRequiredService<ComandosSql>();

        // Fuera de una transacción no hay operación ni dónde inscribirse.
        Assert.Null(operacion.OperacionId);
        _ = Assert.Throws<InvalidOperationException>(() => operacion.Inscribir(new Participante()));

        // Confirmada: el participante escribe dentro de la transacción, después del trabajo, con el identificador de la operación (el mismo en una operación anidada).
        Guid? vista = null;
        Guid? anidada = null;
        var escribe = new Participante(async id => _ = await sql.EjecutarAsync("INSERT INTO reintento_nota (id, texto) VALUES (@id, 'al final')", CancellationToken.None, ("@id", id)));
        Assert.True((await operacion.EjecutarAsync(
            async ct =>
            {
                vista = operacion.OperacionId;
                operacion.Inscribir(escribe);
                operacion.Inscribir(escribe);
                _ = await operacion.EjecutarAsync(
                    _ =>
                    {
                        anidada = operacion.OperacionId;
                        return Task.FromResult(Resultado.Correcto());
                    },
                    ct);
                Assert.Empty(escribe.Llamadas);
                return Resultado.Correcto();
            },
            CancellationToken.None)).EsCorrecto);
        Assert.NotNull(vista);
        Assert.Equal(vista, anidada);
        Assert.Equal(["antes:" + vista, "termina:True"], escribe.Llamadas);
        Assert.Equal(1, await ContarAsync(cadena, "texto = 'al final'"));

        // Revertida por un fallo o por una excepción: no se le pide escribir y se le avisa que terminó sin confirmar.
        var fallo = new Participante();
        Assert.False((await operacion.EjecutarAsync(
            _ =>
            {
                operacion.Inscribir(fallo);
                return Task.FromResult(Resultado.Fallo(new ErrorRegla("prueba.falla", "Falla de prueba.")));
            },
            CancellationToken.None)).EsCorrecto);
        Assert.Equal(["termina:False"], fallo.Llamadas);
        var excepcion = new Participante();
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => operacion.EjecutarAsync<Resultado>(
            _ =>
            {
                operacion.Inscribir(excepcion);
                throw new InvalidOperationException("Error de prueba.");
            },
            CancellationToken.None));
        Assert.Equal(["termina:False"], excepcion.Llamadas);

        // Si un participante falla al escribir, la operación entera se revierte.
        var rompe = new Participante(_ => throw new InvalidOperationException("No pudo escribir."));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => operacion.EjecutarAsync(
            async ct =>
            {
                _ = await sql.EjecutarAsync("INSERT INTO reintento_nota (id, texto) VALUES (@id, 'no debe quedar')", ct, ("@id", Guid.NewGuid()));
                operacion.Inscribir(rompe);
                return Resultado.Correcto();
            },
            CancellationToken.None));
        Assert.Equal("termina:False", rompe.Llamadas[^1]);
        Assert.Equal(0, await ContarAsync(cadena, "texto = 'no debe quedar'"));

        // Cuando ya confirma no admite a nadie más.
        var tardio = new Participante();
        var inscribeTarde = new Participante(_ =>
        {
            operacion.Inscribir(tardio);
            return Task.CompletedTask;
        });
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => operacion.EjecutarAsync(
            _ =>
            {
                operacion.Inscribir(inscribeTarde);
                return Task.FromResult(Resultado.Correcto());
            },
            CancellationToken.None));
        Assert.Contains("ya está confirmando", error.Message, StringComparison.Ordinal);
        Assert.Empty(tardio.Llamadas);

        // Dos operaciones, dos identificadores.
        Guid? otra = null;
        _ = await operacion.EjecutarAsync(
            _ =>
            {
                otra = operacion.OperacionId;
                return Task.FromResult(Resultado.Correcto());
            },
            CancellationToken.None);
        Assert.NotEqual(vista, otra);
    }

    private sealed class GeneradorFijo(params Guid[] valores) : IGeneradorIdentificador
    {
        private int _siguiente;

        public Guid Nuevo() => valores[Math.Min(_siguiente++, valores.Length - 1)];
    }

    /// <summary>Una operación que choca por el ORM con la fila retenida: el error llega envuelto en <see cref="DbUpdateException"/>.</summary>
    private static async Task<Resultado> TrabajoPorElOrmAsync(IServiceProvider alcance, CancellationToken cancelacion)
    {
        var sql = alcance.GetRequiredService<ComandosSql>();
        var notas = alcance.GetRequiredService<ContextoDeNotas>();
        _ = await sql.EjecutarAsync("SET SESSION innodb_lock_wait_timeout = 1", cancelacion);
        var nota = (await notas.Notas.FindAsync([Retenida], cancelacion))!;
        nota.Texto = "tocada";
        _ = await notas.SaveChangesAsync(cancelacion);
        return Resultado.Correcto();
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_IT036_3_una_espera_agotada_que_llega_envuelta_por_el_orm_tambien_se_reintenta()
    {
        var (servicios, cadena) = await PrepararAsync();
        await using var _servicios = servicios;
        await using var alcance = servicios.CreateAsyncScope();
        var s = alcance.ServiceProvider;
        var operacion = s.GetRequiredService<IConexionOperacion>();
        var retenida = await RetenerAsync(cadena);
        var intentos = 0;
        Exception? primero = null;

        var resultado = await ReintentoDeOperacion.EjecutarAsync(
            operacion,
            "prueba",
            async (numero, ct) =>
            {
                intentos++;
                if (numero == 2)
                {
                    _ = await new MySqlCommand("ROLLBACK", retenida).ExecuteNonQueryAsync(CancellationToken.None);
                }

                try
                {
                    return await operacion.EjecutarAsync(c => TrabajoPorElOrmAsync(s, c), ct);
                }
                catch (DbUpdateException ex)
                {
                    primero = ex;
                    throw;
                }
            },
            null,
            CancellationToken.None);
        await retenida.DisposeAsync();

        // El primer intento falló envuelto (el 1205 no es la excepción de arriba, sino su interna) y aun así se repitió y terminó bien.
        Assert.IsType<DbUpdateException>(primero);
        Assert.IsType<MySqlException>(primero.InnerException);
        Assert.Equal(MySqlErrorCode.LockWaitTimeout, ((MySqlException)primero.InnerException).ErrorCode);
        Assert.True(resultado.EsCorrecto);
        Assert.Equal(2, intentos);
        Assert.Equal(1, await ContarAsync(cadena, "texto = 'tocada'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_IT036_3_un_interbloqueo_real_1213_se_reintenta_la_operacion_completa_y_el_efecto_queda_una_sola_vez()
    {
        var (servicios, cadena) = await PrepararAsync();
        await using var _servicios = servicios;
        var otra = Guid.Parse("00000000-0000-7000-8000-0000000b0002");
        await EjecutarAsync(cadena, $"INSERT INTO reintento_nota (id, texto) VALUES (UUID_TO_BIN('{otra}'), 'otra')");
        await EjecutarAsync(cadena, "CREATE TABLE reintento_peso (id INT NOT NULL PRIMARY KEY, texto VARCHAR(50) NOT NULL)");

        // La otra conexión es más pesada (muchas filas escritas): MySQL elige como víctima a la operación, que es la más ligera, y no a ella.
        await using var externa = new MySqlConnection(cadena);
        await externa.OpenAsync();
        _ = await new MySqlCommand("START TRANSACTION", externa).ExecuteNonQueryAsync();
        _ = await new MySqlCommand("INSERT INTO reintento_peso (id, texto) VALUES " + string.Join(",", Enumerable.Range(1, 200).Select(i => $"({i}, 'peso')")), externa).ExecuteNonQueryAsync();
        _ = await new MySqlCommand($"SELECT id FROM reintento_nota WHERE id = UUID_TO_BIN('{otra}') FOR UPDATE", externa).ExecuteScalarAsync();

        await using var alcance = servicios.CreateAsyncScope();
        var s = alcance.ServiceProvider;
        var operacion = s.GetRequiredService<IConexionOperacion>();
        Task? externaEsperando = null;
        var intentos = 0;
        var error = new List<MySqlErrorCode>();

        var resultado = await ReintentoDeOperacion.EjecutarAsync(
            operacion,
            "prueba",
            async (numero, ct) =>
            {
                intentos++;
                try
                {
                    return await operacion.EjecutarAsync(
                        async c =>
                        {
                            var sql = s.GetRequiredService<ComandosSql>();
                            if (numero == 2)
                            {
                                // La víctima ya se revirtió: la otra conexión consiguió lo que pedía; se confirma y suelta todo para que este intento termine.
                                await externaEsperando!;
                                _ = await new MySqlCommand("ROLLBACK", externa).ExecuteNonQueryAsync(CancellationToken.None);
                            }

                            _ = await sql.EjecutarAsync("INSERT INTO reintento_nota (id, texto) VALUES (@i, 'efecto')", c, ("@i", Guid.NewGuid()));
                            _ = await sql.EjecutarAsync("UPDATE reintento_nota SET texto = 'tocada' WHERE id = @id", c, ("@id", Retenida));
                            if (numero == 1)
                            {
                                // La otra conexión pide lo que esta tiene y espera; ahora esta pide lo que la otra tiene: ciclo.
                                externaEsperando = new MySqlCommand($"UPDATE reintento_nota SET texto = 'ajena' WHERE id = UUID_TO_BIN('{Retenida}')", externa).ExecuteNonQueryAsync(CancellationToken.None);
                                await Task.Delay(1500, c);
                                Assert.False(externaEsperando.IsCompleted, "La otra conexión debe estar esperando.");
                            }

                            _ = await sql.EjecutarAsync("UPDATE reintento_nota SET texto = 'tocada-otra' WHERE id = @id", c, ("@id", otra));
                            return Resultado.Correcto();
                        },
                        ct);
                }
                catch (MySqlException ex)
                {
                    error.Add(ex.ErrorCode);
                    throw;
                }
            },
            null,
            CancellationToken.None);

        Assert.True(resultado.EsCorrecto);
        Assert.Equal(2, intentos);
        Assert.Equal([MySqlErrorCode.LockDeadlock], error);
        Assert.Equal(1, await ContarAsync(cadena, "texto = 'efecto'"));
        Assert.Equal(1, await ContarAsync(cadena, "texto = 'tocada'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_IT036_2_el_operacion_id_sale_del_generador_de_identificadores_y_es_el_mismo_en_toda_la_transaccion()
    {
        var fijo = Guid.Parse("00000000-0000-7000-8000-0000000c0001");
        var (servicios, _) = await PrepararAsync(coleccion => coleccion.AddSingleton<IGeneradorIdentificador>(new GeneradorFijo(fijo)));
        await using var _servicios = servicios;
        await using var alcance = servicios.CreateAsyncScope();
        var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();
        var participante = new Participante();
        Guid? visto = null;

        _ = await operacion.EjecutarAsync(
            _ =>
            {
                visto = operacion.OperacionId;
                operacion.Inscribir(participante);
                return Task.FromResult(Resultado.Correcto());
            },
            CancellationToken.None);

        Assert.Equal(fijo, visto);
        Assert.Equal(["antes:" + fijo, "termina:True"], participante.Llamadas);
    }
}
