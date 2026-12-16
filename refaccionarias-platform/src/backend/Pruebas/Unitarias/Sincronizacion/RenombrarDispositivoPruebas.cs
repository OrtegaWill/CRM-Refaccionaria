using Plataforma.Sincronizacion.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Sincronizacion;

/// <summary>IT-692 (SPEC-SYN-002 §10): <c>Dispositivo.Renombrar</c> por estado, recorte y largo. Literales propios (L4); datos ficticios.</summary>
public sealed class RenombrarDispositivoPruebas
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Despues = Ahora.AddMinutes(5);
    private static readonly Guid Empresa = Guid.Parse("00000000-0000-7000-8000-00000000f002");
    private static readonly Guid Sucursal = Guid.Parse("00000000-0000-7000-8000-00000000f003");
    private static readonly ClavePublica Clave = ClavePublica.Crear("EC", "P-256", "4UTWK_P1LgnY2RG1iBw1D38BzRioSBA-6rjA-DU3CdM", "FUOs1lAU_mTGYsc9UpybzNSMPY-s9FT0sIaDRBtOn48")!;

    private static Dispositivo Pendiente() => Dispositivo.Registrar(Guid.NewGuid(), Empresa, Sucursal, "Caja 1", "caja", Ahora, OrigenDelCambio.Servidor).Valor;

    private static Dispositivo Activa()
    {
        var pc = Pendiente();
        Assert.True(pc.Activar(Clave, new DescripcionDePc("equipo", null, null), Ahora, OrigenDelCambio.Servidor).EsCorrecto);
        return pc;
    }

    public static TheoryData<string> Estados => new() { "pendiente", "activa", "suspendida" };

    private static Dispositivo EnEstado(string estado)
    {
        var pc = estado == "pendiente" ? Pendiente() : Activa();
        if (estado == "suspendida")
        {
            Assert.True(pc.Suspender(Ahora, OrigenDelCambio.Servidor).EsCorrecto);
        }

        return pc;
    }

    [Theory]
    [MemberData(nameof(Estados))]
    public void IT692_renombra_desde_pendiente_activa_o_suspendida_con_nombre_recortado_y_version_nueva(string estado)
    {
        var pc = EnEstado(estado);
        var version = pc.Version;

        var r = pc.Renombrar("  Mostrador 2 ", Despues, OrigenDelCambio.Servidor);

        Assert.True(r.EsCorrecto);
        Assert.Equal("Mostrador 2", pc.Nombre);
        Assert.Equal(version + 1, pc.Version);
        Assert.Equal(estado, Dispositivo.NombreDeEstado(pc.Estado));
    }

    [Fact]
    public void IT692_una_revocada_no_se_renombra_transicion_invalida()
    {
        var pc = Activa();
        Assert.True(pc.Revocar(Ahora, OrigenDelCambio.Servidor).EsCorrecto);
        var version = pc.Version;

        var r = pc.Renombrar("Otro", Despues, OrigenDelCambio.Servidor);

        Assert.False(r.EsCorrecto);
        Assert.Equal("syn.dispositivo.transicion_invalida", r.Error!.Codigo);
        Assert.Equal("Caja 1", pc.Nombre);
        Assert.Equal(version, pc.Version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Caja\u0007")]
    public void IT692_nombre_vacio_o_con_control_es_datos_invalidos_con_detalle_del_campo_nombre(string? nombre)
    {
        var pc = Activa();

        var r = pc.Renombrar(nombre, Despues, OrigenDelCambio.Servidor);

        Assert.False(r.EsCorrecto);
        Assert.Equal("syn.datos_invalidos", r.Error!.Codigo);
        Assert.Equal("nombre", Assert.Single(r.Error.Detalle!).Campo);
        Assert.Equal("Caja 1", pc.Nombre);
    }

    [Fact]
    public void IT692_el_largo_maximo_es_100_despues_de_recortar()
    {
        var pc = Activa();

        Assert.True(pc.Renombrar(" " + new string('a', 100) + " ", Despues, OrigenDelCambio.Servidor).EsCorrecto);
        var r = pc.Renombrar(new string('b', 101), Despues, OrigenDelCambio.Servidor);

        Assert.Equal("syn.datos_invalidos", r.Error!.Codigo);
        Assert.Equal(new string('a', 100), pc.Nombre);
    }

    [Fact]
    public void IT692_el_mismo_nombre_no_cambia_nada()
    {
        var pc = Activa();
        var version = pc.Version;

        Assert.True(pc.Renombrar(" Caja 1 ", Despues, OrigenDelCambio.Servidor).EsCorrecto);
        Assert.Equal(version, pc.Version);
    }
}
