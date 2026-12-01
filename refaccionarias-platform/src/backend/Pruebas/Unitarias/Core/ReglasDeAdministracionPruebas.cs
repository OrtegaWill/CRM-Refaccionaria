using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>
/// Reglas puras de las rutas de administración (IT-011): la baja definitiva de sucursal (DEC-075), la reactivación y la edición
/// de usuarios (DEC-080), los roles semilla (SPEC-CORE-001 §7) y el limitador de rechazos (IT-005, m1). Sin base de datos.
/// </summary>
public sealed class ReglasDeAdministracionPruebas
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly OrigenDelCambio Origen = new(Guid.Parse("00000000-0000-7000-8000-0000000000a1"), null);

    private static Sucursal Nueva() => Sucursal.Crear(Guid.NewGuid(), Guid.NewGuid(), "MATRIZ", "Matriz Ficticia", Ahora, Origen).Valor;

    private static Usuario UsuarioNuevo() => Usuario.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ana", "Ana Ficticia", "resumen-ficticio", Ahora.AddHours(48), Ahora, Origen).Valor;

    // ---- baja definitiva (DEC-075) ----

    [Fact]
    public void DEC_075_una_sucursal_activa_pasa_a_baja_y_sube_la_version()
    {
        var sucursal = Nueva();

        Assert.True(sucursal.DarDeBaja(Ahora, Origen).EsCorrecto);

        Assert.Equal(EstadoSucursal.Baja, sucursal.Estado);
        Assert.Equal(2, sucursal.Version);
    }

    [Fact]
    public void DEC_075_una_sucursal_suspendida_tambien_pasa_a_baja()
    {
        var sucursal = Nueva();
        sucursal.Suspender(Ahora, Origen);

        Assert.True(sucursal.DarDeBaja(Ahora, Origen).EsCorrecto);
        Assert.Equal(EstadoSucursal.Baja, sucursal.Estado);
    }

    [Fact]
    public void DEC_075_una_sucursal_de_baja_no_se_reactiva_no_se_suspende_no_se_edita_ni_se_da_de_baja_otra_vez()
    {
        var sucursal = Nueva();
        sucursal.DarDeBaja(Ahora, Origen);
        var version = sucursal.Version;

        var resultados = new[]
        {
            sucursal.Reactivar(Ahora, Origen),
            sucursal.Suspender(Ahora, Origen),
            sucursal.Editar(version, "Otro nombre", Ahora, Origen),
            sucursal.DarDeBaja(Ahora, Origen),
        };

        Assert.All(resultados, r => Assert.Equal(ErroresCore.CodigoTransicionInvalida, r.Error!.Codigo));
        Assert.Equal(EstadoSucursal.Baja, sucursal.Estado);
        Assert.Equal("Matriz Ficticia", sucursal.Nombre);
        Assert.Equal(version, sucursal.Version);
        Assert.False(new SucursalConsultada(sucursal.Id, sucursal.EmpresaId, sucursal.Codigo, sucursal.Nombre, sucursal.Estado).AceptaOperaciones);
    }

    // ---- usuarios (DEC-080) ----

    [Fact]
    public void DEC_080_un_usuario_desactivado_se_reactiva_y_solo_ese()
    {
        var usuario = UsuarioNuevo();
        Assert.Equal(ErroresCore.CodigoTransicionDeUsuarioInvalida, usuario.Reactivar(Ahora, Origen).Error!.Codigo);
        usuario.Desactivar(Ahora, Origen);

        Assert.True(usuario.Reactivar(Ahora, Origen).EsCorrecto);

        Assert.Equal(EstadoDeUsuario.Activo, usuario.Estado);
        usuario.Bloquear(Ahora, Origen);
        Assert.False(usuario.Reactivar(Ahora, Origen).EsCorrecto);
        Assert.Equal(EstadoDeUsuario.Bloqueado, usuario.Estado);
    }

    [Fact]
    public void FR_CORE_004_editar_un_usuario_cambia_el_nombre_y_no_el_nombre_de_acceso_y_exige_la_version()
    {
        var usuario = UsuarioNuevo();

        Assert.Equal(ErroresCore.CodigoVersionObsoleta, usuario.Editar(7, "Otro", Ahora, Origen).Error!.Codigo);
        Assert.Equal(ErroresCore.CodigoDatosInvalidos, usuario.Editar(1, "  ", Ahora, Origen).Error!.Codigo);
        Assert.True(usuario.Editar(1, "  Ana Nueva ", Ahora, Origen).EsCorrecto);

        Assert.Equal("Ana Nueva", usuario.Nombre);
        Assert.Equal("ana", usuario.NombreAcceso);
        Assert.Equal(2, usuario.Version);
        Assert.True(usuario.Editar(2, "Ana Nueva", Ahora, Origen).EsCorrecto);
        Assert.Equal(2, usuario.Version);
    }

    // ---- roles semilla (SPEC-CORE-001 §7) ----

    [Fact]
    public void SPEC_CORE_001_7_un_rol_semilla_no_tiene_empresa_y_uno_de_empresa_no_es_semilla()
    {
        var semilla = Rol.Crear(Guid.NewGuid(), null, "Plantilla", esSemilla: true, Ahora, Origen).Valor;
        var deEmpresa = Rol.Crear(Guid.NewGuid(), Guid.NewGuid(), "Propio", esSemilla: false, Ahora, Origen).Valor;

        Assert.Null(semilla.EmpresaId);
        Assert.True(semilla.EsSemilla);
        Assert.NotNull(deEmpresa.EmpresaId);
        Assert.Throws<ArgumentException>(() => Rol.Crear(Guid.NewGuid(), Guid.NewGuid(), "Mala", esSemilla: true, Ahora, Origen));
        Assert.Throws<ArgumentException>(() => Rol.Crear(Guid.NewGuid(), null, "Mala", esSemilla: false, Ahora, Origen));
    }

    [Fact]
    public void SPEC_CORE_001_7_un_rol_semilla_no_se_edita_y_uno_de_empresa_si_con_su_version()
    {
        var semilla = Rol.Crear(Guid.NewGuid(), null, "Plantilla", esSemilla: true, Ahora, Origen).Valor;
        var propio = Rol.Crear(Guid.NewGuid(), Guid.NewGuid(), "Propio", esSemilla: false, Ahora, Origen).Valor;

        Assert.Equal(ErroresCore.CodigoRolSemillaNoEditable, semilla.Editar(1, "Otro", Ahora, Origen).Error!.Codigo);
        Assert.Equal("Plantilla", semilla.Nombre);
        Assert.Equal(ErroresCore.CodigoVersionObsoleta, propio.Editar(9, "Otro", Ahora, Origen).Error!.Codigo);
        Assert.True(propio.Editar(1, "Otro", Ahora, Origen).EsCorrecto);
        Assert.Equal(("Otro", 2), (propio.Nombre, propio.Version));
    }

    // ---- limitador de rechazos (IT-005, m1) ----

    private static readonly TimeSpan Ventana = TimeSpan.FromSeconds(60);

    [Fact]
    public void M1_una_terminal_escribe_hasta_su_limite_en_la_ventana_y_no_mas()
    {
        var limitador = new LimitadorDeRechazos();

        var permitidos = Enumerable.Range(0, 10).Select(_ => limitador.Permitir("t1", Ahora, 3, Ventana)).ToList();

        Assert.Equal([true, true, true, false, false, false, false, false, false, false], permitidos);
    }

    [Fact]
    public void M1_al_terminar_la_ventana_la_terminal_vuelve_a_escribir()
    {
        var limitador = new LimitadorDeRechazos();
        for (var i = 0; i < 3; i++)
        {
            limitador.Permitir("t1", Ahora, 3, Ventana);
        }

        Assert.False(limitador.Permitir("t1", Ahora.AddSeconds(59), 3, Ventana));
        Assert.True(limitador.Permitir("t1", Ahora.AddSeconds(60), 3, Ventana));
        Assert.True(limitador.Permitir("t1", Ahora.AddSeconds(61), 3, Ventana));
        Assert.True(limitador.Permitir("t1", Ahora.AddSeconds(62), 3, Ventana));
        Assert.False(limitador.Permitir("t1", Ahora.AddSeconds(63), 3, Ventana));
    }

    [Fact]
    public void M1_cada_terminal_tiene_su_propio_cupo()
    {
        var limitador = new LimitadorDeRechazos();
        Assert.True(limitador.Permitir("t1", Ahora, 1, Ventana));
        Assert.False(limitador.Permitir("t1", Ahora, 1, Ventana));

        Assert.True(limitador.Permitir("t2", Ahora, 1, Ventana));
        Assert.True(limitador.Permitir(LimitadorDeRechazos.TerminalDesconocida, Ahora, 1, Ventana));
    }

    [Fact]
    public async Task M1_con_muchos_hilos_a_la_vez_se_permite_exactamente_el_limite()
    {
        // Determinista: el limitador es una sección crítica; no depende de cuándo corra cada hilo.
        var limitador = new LimitadorDeRechazos();

        var resultados = await Task.WhenAll(Enumerable.Range(0, 400).Select(_ => Task.Run(() => limitador.Permitir("t1", Ahora, 50, Ventana))));

        Assert.Equal(50, resultados.Count(r => r));
        Assert.Equal(350, resultados.Count(r => !r));
    }

    [Fact]
    public void M1_el_limite_y_la_ventana_de_la_configuracion_se_validan()
    {
        Assert.Empty(new OpcionesDeSesion().Validar());
        Assert.Contains(new OpcionesDeSesion { RechazosPorVentana = 0 }.Validar(), p => p.Contains("RechazosPorVentana", StringComparison.Ordinal));
        Assert.Contains(new OpcionesDeSesion { VentanaDeRechazosSegundos = 0 }.Validar(), p => p.Contains("VentanaDeRechazosSegundos", StringComparison.Ordinal));
    }

    [Fact]
    public void M1_una_terminal_sin_cupo_en_cero_no_escribe_nada()
    {
        Assert.False(new LimitadorDeRechazos().Permitir("t1", Ahora, 0, Ventana));
    }

    // ---- paginación (catalogo-api §1) ----

    [Theory]
    [InlineData(null, null, 1, 50)]
    [InlineData(3, 10, 3, 10)]
    [InlineData(0, 0, 1, 1)]
    [InlineData(2, 9999, 2, 200)]
    public void Catalogo_la_pagina_se_normaliza_con_tamano_maximo_200(int? pagina, int? tamano, int paginaEsperada, int tamanoEsperado)
    {
        var p = ParametrosDePagina.Normalizar(pagina, tamano);

        Assert.Equal((paginaEsperada, tamanoEsperado), (p.Pagina, p.Tamano));
        Assert.Equal((paginaEsperada - 1) * tamanoEsperado, p.Saltar);
    }

    [Fact]
    public void Resultado_de_un_error_de_regla_con_detalle_conserva_el_codigo()
    {
        Assert.Equal(ErroresCore.CodigoUltimoAdministrador, ErroresCore.UltimoAdministrador().Codigo);
        Assert.Equal(ErroresCore.CodigoAsignacionFueraDeLaEmpresa, ErroresCore.AsignacionFueraDeLaEmpresa().Codigo);
        Assert.Equal("core.permiso.denegado", ErroresDeCanal.PermisoDenegado().Codigo);
        Assert.DoesNotContain("core.", ErroresDeCanal.PermisoDenegado().Mensaje, StringComparison.Ordinal);
        Assert.Equal(new DetalleError("permisos", "x"), ErroresCore.PermisoDesconocido("x").Detalle.Single());
    }
}
