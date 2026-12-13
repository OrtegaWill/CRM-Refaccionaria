using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Pausa controlada: la primera operación que bloquea una empresa se detiene justo después de tomar el bloqueo y espera a que la
/// prueba la suelte. Así el orden de las dos operaciones no depende del azar ni del reloj.
/// </summary>
public sealed class PausaDePrueba
{
    private int _tomada;

    public bool Armada { get; set; }

    public TaskCompletionSource Dentro { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Liberar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task DespuesDeBloquearAsync()
    {
        if (!Armada || Interlocked.Exchange(ref _tomada, 1) == 1)
        {
            return;
        }

        Dentro.SetResult();
        await Liberar.Task;
    }
}

/// <summary>Decora el repositorio real de empresas: después de bloquear una empresa, hace la pausa.</summary>
internal sealed class RepositorioDeEmpresasConPausa(IRepositorioEmpresas interno, PausaDePrueba pausa) : IRepositorioEmpresas
{
    public Task<bool> ExisteIdentificadorFiscalAsync(Guid organizacionId, string identificadorFiscal, Guid? exceptoEmpresaId, CancellationToken cancelacion) =>
        interno.ExisteIdentificadorFiscalAsync(organizacionId, identificadorFiscal, exceptoEmpresaId, cancelacion);

    public Task AgregarAsync(Empresa empresa, CancellationToken cancelacion) => interno.AgregarAsync(empresa, cancelacion);

    public Task<Empresa?> BuscarParaModificarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion) =>
        interno.BuscarParaModificarAsync(organizacionId, id, cancelacion);

    public Task GuardarAsync(CancellationToken cancelacion) => interno.GuardarAsync(cancelacion);

    public Task<Empresa?> BuscarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion) => interno.BuscarAsync(organizacionId, id, cancelacion);

    public Task<IReadOnlyList<Empresa>> ListarAsync(Guid organizacionId, CancellationToken cancelacion) => interno.ListarAsync(organizacionId, cancelacion);

    public async Task BloquearAsync(Guid empresaId, CancellationToken cancelacion)
    {
        await interno.BloquearAsync(empresaId, cancelacion);
        await pausa.DespuesDeBloquearAsync();
    }
}

/// <summary>
/// Dos operaciones simultáneas que, juntas, dejarían a la empresa sin administrador (SPEC-CORE-001 §7; criterio 11 de IT-011). Cada
/// una, vista sola, es válida: la empresa tiene dos administradores. Sin el bloqueo de la empresa las dos pasarían y no quedaría
/// ninguno. La prueba es determinista: la primera operación se detiene dentro de su transacción, con el bloqueo tomado; la segunda
/// arranca y la prueba espera a observar en la base que está bloqueada esperando (no un tiempo fijo); entonces suelta a la primera.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class UltimoAdministradorConcurrentePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Organizacion = EscenarioDeSesion.OrganizacionId;

    private sealed record Administrador(UsuarioDto Usuario, RolDetalleDto Rol);

    private delegate Task<Resultado> Quitar(EscenarioDeSesion e, Administrador administrador);

    private static readonly Dictionary<string, Quitar> Operaciones = new()
    {
        ["desactivar"] = (e, a) => e.EnOperacionAsync(async s => (Resultado)await s.GetRequiredService<DesactivarUsuario>().EjecutarAsync(Organizacion, EscenarioDeSesion.EmpresaId, a.Usuario.Id, OrigenDelCambio.Anonimo, CancellationToken.None)),
        ["bloquear"] = (e, a) => e.EnOperacionAsync(async s => (Resultado)await s.GetRequiredService<BloquearUsuario>().EjecutarAsync(Organizacion, EscenarioDeSesion.EmpresaId, a.Usuario.Id, OrigenDelCambio.Anonimo, CancellationToken.None)),
        ["quitar-asignacion"] = async (e, a) =>
        {
            var asignacion = Guid.Parse(await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM core_asignacion_rol WHERE usuario_id = UUID_TO_BIN('{a.Usuario.Id}')"));
            return await e.EnOperacionAsync(s => s.GetRequiredService<QuitarAsignacion>().EjecutarAsync(Organizacion, EscenarioDeSesion.EmpresaId, a.Usuario.Id, asignacion, CancellationToken.None));
        },
        ["editar-rol"] = (e, a) => e.EnOperacionAsync(async s => (Resultado)await s.GetRequiredService<EditarRol>().EjecutarAsync(
            EscenarioDeSesion.EmpresaId, a.Rol.Id, a.Rol.Version, new DatosDeRol(a.Rol.Nombre, []), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None)),
    };

    [Theory]
    [InlineData("desactivar", "desactivar")]
    [InlineData("bloquear", "desactivar")]
    [InlineData("quitar-asignacion", "quitar-asignacion")]
    [InlineData("editar-rol", "desactivar")]
    [InlineData("desactivar", "editar-rol")]
    public async Task AC_IT011_11_dos_operaciones_simultaneas_que_juntas_quitarian_a_los_dos_administradores_dejan_a_uno(string primera, string segunda)
    {
        var pausa = new PausaDePrueba();
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql,
            RutaDeMigracionesDelProducto,
            servicios: s =>
            {
                s.AddSingleton(pausa);
                var real = Type.GetType("Plataforma.Core.Infraestructura.Repositorios.RepositorioEmpresas, Plataforma.Core.Infraestructura", throwOnError: true)!;
                s.AddScoped<IRepositorioEmpresas>(p => new RepositorioDeEmpresasConPausa((IRepositorioEmpresas)ActivatorUtilities.CreateInstance(p, real), pausa));
            });
        // Cada administrador con su propio rol, de modo que quitar uno no quite al otro.
        var a1 = await AdministradorAsync(e, "admin-1");
        var a2 = await AdministradorAsync(e, "admin-2");
        Assert.Equal(2, await Administradores(e));

        pausa.Armada = true;
        var t1 = Task.Run(() => Operaciones[primera](e, a1));
        await pausa.Dentro.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var t2 = Task.Run(() => Operaciones[segunda](e, a2));
        await EsperarAsync(async () => t2.IsCompleted || await HayUnaOperacionEsperandoUnBloqueoAsync(e));
        pausa.Liberar.SetResult();
        var r1 = await t1;
        var r2 = await t2;

        Assert.True(r1.EsCorrecto, "La primera operación, que tenía el bloqueo, debía pasar: " + r1.Error?.Mensaje);
        Assert.False(r2.EsCorrecto);
        Assert.Equal(ErroresCore.CodigoUltimoAdministrador, r2.Error!.Codigo);
        Assert.Equal(1, await Administradores(e));
    }

    private static async Task<Administrador> AdministradorAsync(EscenarioDeSesion e, string nombre)
    {
        var (usuario, rol) = await e.CrearAdministradorAsync(nombre);
        return new Administrador(usuario, rol);
    }

    /// <summary>Administradores activos con alcance de toda la empresa, contados directamente en la base.</summary>
    private static async Task<long> Administradores(EscenarioDeSesion e) =>
        await e.ConsultarEscalarAsync<long>(
            "SELECT COUNT(DISTINCT u.id) FROM core_usuario u "
            + "JOIN core_asignacion_rol a ON a.usuario_id = u.id AND a.tipo_alcance = 'empresa' "
            + "JOIN core_rol r ON r.id = a.rol_id AND r.empresa_id = a.alcance_id "
            + "WHERE u.estado = 'activo' AND (SELECT COUNT(*) FROM core_rol_permiso rp JOIN core_permiso p ON p.id = rp.permiso_id "
            + "WHERE rp.rol_id = r.id AND p.codigo IN ('core.usuario.administrar', 'core.rol.administrar')) = 2");

    /// <summary>MySQL lo dice con precisión: una espera de bloqueo de fila existe mientras una transacción espera a otra.</summary>
    private static async Task<bool> HayUnaOperacionEsperandoUnBloqueoAsync(EscenarioDeSesion e) =>
        await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM performance_schema.data_lock_waits") > 0;

    /// <summary>Espera a que se cumpla una condición observable. No es un tiempo fijo: termina en cuanto la condición se ve, y falla si no llega.</summary>
    private static async Task EsperarAsync(Func<Task<bool>> condicion)
    {
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (!await condicion())
        {
            Assert.True(DateTime.UtcNow < limite, "La segunda operación no llegó a esperar el bloqueo de la empresa.");
            await Task.Delay(20);
        }
    }
}
