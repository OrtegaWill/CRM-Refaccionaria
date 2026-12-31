using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Automotriz.Contratos;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compras.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Plataforma.Taller.Contratos;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// IT-037: los cinco módulos de negocio (AUT, VEN, POS, FIN y COM) están registrados, vacíos, con las dependencias de <c>arquitectura-modular.md</c> §3, los permisos de
/// <c>permisos.md</c>, los eventos de <c>catalogo-api.md</c> §7 y los contratos con la firma de sus especificaciones. Los literales son de la prueba, no del código (L4).
/// </summary>
public sealed class ModulosDeNegocioPruebas
{
    private const string RaizCasos = "Plataforma.Pruebas.Arquitectura.Casos.Mutaciones";
    private const string RaizControl = "Plataforma.Pruebas.Arquitectura.Casos.Control";

    private static readonly Assembly[] Casos = [typeof(ModulosDeNegocioPruebas).Assembly];

    private static IModulo Modulo(string codigo) => ModulosDeSucursal.Todos.Single(m => m.Declaracion.Codigo == codigo);

    // ---- registro ----

    [Fact]
    public void AC_IT037_1_los_cinco_modulos_estan_registrados_en_las_dos_listas_del_anfitrion()
    {
        string[] nuevos = ["aut", "ven", "pos", "fin", "com", "tal"];

        Assert.All(nuevos, c => Assert.Contains(c, ModulosDeSucursal.Todos.Select(m => m.Declaracion.Codigo)));
        Assert.All(nuevos, c => Assert.Contains(c, ModulosDeSucursal.DelProducto.Select(m => m.Declaracion.Codigo)));
        Assert.Equal(ModulosDeSucursal.Todos.Select(m => m.Declaracion.Codigo).Order(StringComparer.Ordinal), ModulosDeSucursal.DelProducto.Select(m => m.Declaracion.Codigo).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AC_IT037_1_el_grafo_de_los_modulos_cargados_es_valido_sin_ciclos_ni_dependencias_inexistentes()
    {
        var ordenado = ValidadorModulos.Validar(ModulosDeSucursal.DelProducto.Select(m => m.Declaracion));

        Assert.Equal(14, ordenado.Count);
    }

    [Theory]
    [InlineData("aut", new[] { "cat", "ter" })]
    [InlineData("ven", new[] { "ter", "cat" })]
    [InlineData("pos", new[] { "ven" })]
    [InlineData("fin", new[] { "ter" })]
    [InlineData("com", new[] { "ter", "inv" })]
    [InlineData("tal", new[] { "ter", "cat", "ven" })]
    public void AC_IT037_3_las_dependencias_declaradas_son_las_del_grafo_obligatorio_de_arquitectura_modular(string codigo, string[] dependencias)
    {
        Assert.Equal(dependencias, Modulo(codigo).Declaracion.Dependencias);
        Assert.Equal(dependencias, TablaDeModulos.Todos.Single(m => m.Codigo == codigo).Dependencias);
    }

    [Theory]
    [InlineData("com", "ter,inv")]
    [InlineData("ven", "ter,cat")]
    [InlineData("pos", "ven")]
    [InlineData("fin", "ter")]
    [InlineData("aut", "cat,ter")]
    [InlineData("tal", "ter,cat,ven")]
    public void AC_IT037_3_core_modulo_requiere_dice_lo_mismo_que_la_declaracion_del_modulo(string codigo, string requiere)
    {
        var migracion = File.ReadAllText(Path.Combine(ReglasArquitectura.RaizDePlataforma(), "database", "migrations", "core", "0005_autorizaciones_bitacora_configuracion.sql"));

        Assert.Matches(new Regex($@"'{codigo}', '[A-Z]+', '{Regex.Escape(requiere)}'", RegexOptions.None, TimeSpan.FromSeconds(5)), migracion);
        Assert.Equal(requiere, string.Join(',', Modulo(codigo).Declaracion.Dependencias));
    }

    // ---- criterio 3: ninguna referencia que no debe existir ----

    [Fact]
    public void AC_IT037_3_ventas_no_conoce_a_pos_ni_a_aut_ni_a_compras_e_inventarios_no_conoce_a_compras()
    {
        var ventas = TablaDeModulos.Permitidos(TablaDeModulos.PorNombre("Ventas"));
        Assert.DoesNotContain("pos", ventas);
        Assert.DoesNotContain("aut", ventas);
        Assert.DoesNotContain("com", ventas);
        Assert.Equal(["cat", "core", "fin", "inv", "ter"], ventas.Order(StringComparer.Ordinal));

        Assert.DoesNotContain("com", TablaDeModulos.Permitidos(TablaDeModulos.PorNombre("Inventarios")));
        Assert.DoesNotContain("pos", TablaDeModulos.Permitidos(TablaDeModulos.PorNombre("Finanzas")));
        Assert.DoesNotContain("ven", TablaDeModulos.Permitidos(TablaDeModulos.PorNombre("Finanzas")));
    }

    [Fact]
    public void AC_IT037_3_el_codigo_real_de_los_cinco_modulos_cumple_las_reglas_a_b_y_d()
    {
        var real = CodigoDescubierto.Ensamblados;
        foreach (var nombre in new[] { "Automotriz", "Ventas", "Caja", "Finanzas", "Compras", "Taller" })
        {
            var modulo = TablaDeModulos.PorNombre(nombre);
            Assert.NotEmpty(ReglasArquitectura.TiposDe(real, $"Plataforma.{nombre}.Contratos"));
            Assert.True(ReglasArquitectura.SoloContratosAjenos(real, "Plataforma", modulo).Cumple, nombre);
            Assert.True(ReglasArquitectura.SoloGrafoPermitido(real, "Plataforma", modulo).Cumple, nombre);
            Assert.True(ReglasArquitectura.CapasLimpias(real, "Plataforma", modulo).Cumple, nombre);
        }
    }

    [Fact]
    public void AC_IT037_3_mutacion_ventas_con_una_referencia_a_pos_o_a_aut_hace_fallar_la_regla_b()
    {
        var resultado = ReglasArquitectura.SoloGrafoPermitido(Casos, RaizCasos, TablaDeModulos.PorNombre("Ventas"));

        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("VentaQueConoceALaCaja", StringComparison.Ordinal));
        Assert.Contains(resultado.Violaciones, v => v.Contains("VentaQueConoceAAutomotriz", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT037_3_mutacion_inventarios_que_consulta_a_compras_hace_fallar_la_regla_b()
    {
        var resultado = ReglasArquitectura.SoloGrafoPermitido(Casos, RaizCasos, TablaDeModulos.PorNombre("Inventarios"));

        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("InventarioQueConsultaCompras", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT037_3_control_ventas_con_sus_dependencias_y_sus_integraciones_opcionales_no_viola_la_regla_b()
    {
        var resultado = ReglasArquitectura.SoloGrafoPermitido(Casos, RaizControl, TablaDeModulos.PorNombre("Ventas"));

        Assert.True(resultado.Cumple, resultado.ToString());
        Assert.Contains(ReglasArquitectura.TiposDe(Casos, $"{RaizControl}.Ventas"), t => t.Name == "VentaConIntegracionesPermitidas");
    }

    // ---- criterio 4: lo que dice la columna «Si falta» ----

    [Theory]
    [InlineData("ven", new[] { "inv", "fin" })]
    [InlineData("pos", new[] { "fin" })]
    [InlineData("com", new[] { "fin" })]
    [InlineData("aut", new[] { "inv" })]
    [InlineData("tal", new[] { "aut", "inv" })]
    public void AC_IT037_4_las_integraciones_opcionales_declaradas_son_las_de_la_matriz_y_dicen_que_pasa_si_faltan(string codigo, string[] opcionales)
    {
        var siFalta = codigo switch
        {
            "ven" => IntegracionesOpcionalesDeVentas.SiFalta,
            "pos" => IntegracionesOpcionalesDeCaja.SiFalta,
            "com" => IntegracionesOpcionalesDeCompras.SiFalta,
            "tal" => IntegracionesOpcionalesDeTaller.SiFalta,
            _ => IntegracionesOpcionalesDeAutomotriz.SiFalta,
        };

        Assert.Equal(opcionales.Order(StringComparer.Ordinal), siFalta.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(opcionales.Order(StringComparer.Ordinal), TablaDeModulos.Todos.Single(m => m.Codigo == codigo).IntegracionesOpcionales.Order(StringComparer.Ordinal));
        Assert.All(siFalta.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
    }

    [Fact]
    public async Task AC_IT037_4_sin_implementacion_cada_integracion_opcional_responde_nulo_y_no_una_excepcion()
    {
        // El anfitrión real, sin iniciarlo: FIN todavía no implementa sus contratos. Sin sesión (segundo plano) no se pregunta la habilitación.
        var aplicacion = AnfitrionSucursal.Construir(Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(), ModulosDeSucursal.Todos);
        await using var alcance = aplicacion.Services.CreateAsyncScope();
        var p = alcance.ServiceProvider;

        // Nulo si y solo si no hay implementación registrada: sigue valiendo cuando FIN implemente sus contratos.
        Assert.Equal(p.GetService<ICredito>() is not null, await p.GetRequiredService<Plataforma.Ventas.Aplicacion.IIntegracionOpcional<ICredito>>().ObtenerAsync(CancellationToken.None) is not null);
        Assert.Equal(p.GetService<ISaldosFavor>() is not null, await p.GetRequiredService<Plataforma.Ventas.Aplicacion.IIntegracionOpcional<ISaldosFavor>>().ObtenerAsync(CancellationToken.None) is not null);
        Assert.Equal(p.GetService<IAbonos>() is not null, await p.GetRequiredService<Plataforma.Caja.Aplicacion.IIntegracionOpcional<IAbonos>>().ObtenerAsync(CancellationToken.None) is not null);

        // INV sí está cargado: sin sesión se devuelve su implementación.
        Assert.NotNull(await p.GetRequiredService<Plataforma.Ventas.Aplicacion.IIntegracionOpcional<Plataforma.Inventarios.Contratos.IMovimientosPorDocumento>>().ObtenerAsync(CancellationToken.None));
        Assert.NotNull(await p.GetRequiredService<Plataforma.Compras.Aplicacion.IIntegracionOpcional<Plataforma.Inventarios.Contratos.IMovimientosPorDocumento>>().ObtenerAsync(CancellationToken.None));
        Assert.NotNull(await p.GetRequiredService<Plataforma.Automotriz.Aplicacion.IIntegracionOpcional<Plataforma.Inventarios.Contratos.IExistencias>>().ObtenerAsync(CancellationToken.None));
        Assert.NotNull(await p.GetRequiredService<Plataforma.Taller.Aplicacion.IIntegracionOpcional<Plataforma.Inventarios.Contratos.IExistencias>>().ObtenerAsync(CancellationToken.None));
        Assert.Equal(p.GetService<ICompatibilidad>() is not null, await p.GetRequiredService<Plataforma.Taller.Aplicacion.IIntegracionOpcional<ICompatibilidad>>().ObtenerAsync(CancellationToken.None) is not null);
    }

    // ---- permisos, eventos y contratos con literales de la prueba ----

    [Theory]
    [InlineData("aut", new[] { "aut.catalogo.importar", "aut.compatibilidad.revisar" })]
    [InlineData("tal", new[]
    {
        "tal.cita.administrar", "tal.orden.abrir", "tal.orden.consultar", "tal.orden.consultar_todas", "tal.importe.consultar", "tal.diagnostico.registrar", "tal.presupuesto.elaborar",
        "tal.presupuesto.registrar_autorizacion", "tal.asignacion.administrar", "tal.refaccion.solicitar", "tal.refaccion.entregar", "tal.refaccion.devolver", "tal.actividad.registrar",
        "tal.mano_obra.precio_bajo_minimo.autorizar", "tal.calidad.liberar", "tal.orden.cerrar", "tal.orden.entregar", "tal.entrega.sin_pago.autorizar", "tal.orden.cancelar", "tal.garantia.registrar",
        "tal.orden.cancelacion.autorizar", "tal.consumo_no_cobrado.autorizar",
    })]
    [InlineData("pos", new[] { "pos.turno.abrir", "pos.cobro.registrar", "pos.movimiento.registrar", "pos.movimiento.autorizar_retiro", "pos.corte.realizar", "pos.corte.autorizar_diferencia", "pos.turno.reabrir" })]
    [InlineData("fin", new[] { "fin.credito.administrar", "fin.credito.autorizar_excedente", "fin.abono.registrar", "fin.abono.autorizar_reversa", "fin.abono.autorizar_descuento", "fin.saldo_inicial.cargar", "fin.saldo_inicial.autorizar_reversa", "fin.cxp.administrar", "fin.cxp.autorizar_reversa", "fin.cxp.consultar" })]
    [InlineData("com", new[] { "com.compra.registrar", "com.recepcion.registrar", "com.recepcion.autorizar", "com.devolucion.registrar", "com.requisicion.registrar", "com.documento_proveedor.registrar", "com.documento_proveedor.autorizar_diferencia", "com.compra.autorizar" })]
    [InlineData("ven", new[]
    {
        "ven.cotizacion.crear", "ven.cotizacion.consultar_todas", "ven.venta.crear", "ven.descuento.manual", "ven.descuento.autorizar", "ven.precio.modificar", "ven.precio.autorizar", "ven.margen.autorizar",
        "ven.venta.cancelar", "ven.cancelacion.autorizar", "ven.devolucion.registrar", "ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo", "ven.anticipo.recibir", "ven.anticipo.autorizar",
    })]
    public void AC_IT037_2_los_permisos_declarados_son_los_de_permisos_md_y_cada_uno_lleva_el_prefijo_de_su_modulo(string codigo, string[] permisos)
    {
        var declarados = Modulo(codigo).Declaracion.Permisos;

        Assert.Equal(permisos, declarados.Select(p => p.Codigo));
        Assert.All(declarados, p => Assert.StartsWith(codigo + ".", p.Codigo, StringComparison.Ordinal));
        Assert.All(declarados, p => Assert.Contains("Administrador de empresa", p.RolesDeOrigen));
        Assert.All(declarados, p => Assert.False(string.IsNullOrWhiteSpace(p.Descripcion)));
    }

    [Fact]
    public void AC_IT037_2_solo_los_permisos_con_limite_de_permisos_md_lo_admiten()
    {
        var conLimite = new[] { "ven", "fin", "tal", "com" }
            .SelectMany(c => Modulo(c).Declaracion.Permisos).Where(p => p.AdmiteLimite).Select(p => p.Codigo).Order(StringComparer.Ordinal);

        Assert.Equal(["com.compra.autorizar", "fin.credito.autorizar_excedente", "tal.mano_obra.precio_bajo_minimo.autorizar", "tal.orden.cancelar", "ven.descuento.autorizar", "ven.descuento.manual", "ven.precio.autorizar", "ven.precio.modificar"], conLimite);
        Assert.All(new[] { "aut", "pos" }.SelectMany(c => Modulo(c).Declaracion.Permisos), p => Assert.False(p.AdmiteLimite));
    }

    [Fact]
    public void AC_IT037_2_ningun_permiso_se_declara_en_dos_modulos()
    {
        var todos = ModulosDeSucursal.Todos.SelectMany(m => m.Declaracion.Permisos.Select(p => p.Codigo)).ToList();

        Assert.Equal(todos.Count, todos.Distinct().Count());
    }

    [Fact]
    public void Los_eventos_de_cada_modulo_son_los_de_catalogo_api_y_llevan_su_prefijo()
    {
        Assert.Equal([
                "pos.caja.registrada", "pos.caja.actualizada", "pos.turno.abierto", "pos.turno.cerrado", "pos.turno.reabierto", "pos.movimiento.registrado", "pos.arqueo.registrado",
                "pos.pago.registrado", "pos.pago.devuelto",
            ], Constantes(typeof(EventosDeCaja)));
        Assert.Equal([
                "fin.linea_credito.actualizada", "fin.documento_cobrar.registrado", "fin.aplicacion.registrada", "fin.saldo_favor.movido", "fin.abono.registrado", "fin.abono.revertido",
                "fin.credito.bloqueado", "fin.saldo_inicial.aplicado", "fin.saldo_inicial.revertido",
                "fin.documento_pagar.registrado", "fin.documento_pagar.cancelado", "fin.documento_pagar.programado", "fin.saldo_favor_proveedor.movido", "fin.pago_proveedor.registrado", "fin.pago_proveedor.revertido",
            ], Constantes(typeof(EventosDeFinanzas)));
        Assert.Equal([
                "com.compra.registrada", "com.compra.actualizada", "com.compra.cancelada", "com.compra.cerrada", "com.recepcion.registrada", "com.recepcion.corregida", "com.devolucion.registrada",
                "com.requisicion.registrada", "com.requisicion.actualizada", "com.requisicion.cancelada", "com.requisicion.rechazada",
                "com.cotizacion_proveedor.registrada", "com.cotizacion_proveedor.descartada",
                "com.orden.registrada", "com.orden.actualizada", "com.orden.autorizada", "com.orden.enviada", "com.orden.cancelada", "com.orden.cerrada", "com.documento_proveedor.registrado", "com.documento_proveedor.cancelado",
            ], Constantes(typeof(EventosDeCompras)));
        Assert.Equal(
            [
                "aut.aplicacion.registrada", "aut.aplicacion.actualizada", "aut.aplicacion.revisada", "aut.referencia_cruzada.registrada", "aut.referencia_cruzada.actualizada",
                "aut.vinculo.registrado", "aut.vinculo.actualizado", "aut.numero_alterno.registrado", "aut.numero_alterno.actualizado", "aut.version.activada", "aut.unidad_vehiculo.actualizado",
            ],
            Constantes(typeof(EventosDeAutomotriz)));
        Assert.Equal(
            [
                "tal.orden.abierta", "tal.orden.presupuestada", "tal.orden.autorizada", "tal.orden.rechazada", "tal.orden.terminada", "tal.orden.entregada", "tal.orden.cancelada",
                "tal.recomendacion.registrada", "tal.orden.actualizada", "tal.cita.guardada", "tal.hallazgo.guardado", "tal.presupuesto.descartado", "tal.tecnico.registrado", "tal.tecnico.actualizado",
                "tal.bahia.registrada", "tal.bahia.actualizada", "tal.asignacion.registrada", "tal.asignacion.cerrada", "tal.refaccion.entregada", "tal.refaccion.devuelta", "tal.surtido.actualizado",
                "tal.linea.sustituida", "tal.actividad.registrada", "tal.actividad.actualizada", "tal.calidad.registrada", "tal.cobro_complementario.generado", "tal.consumo.clasificado", "tal.garantia.otorgada",
            ],
            Constantes(typeof(EventosDeTaller)));
        Assert.Equal(
            [
                "ven.cotizacion.creada", "ven.cotizacion.actualizada", "ven.cotizacion.convertida", "ven.cotizacion.vencida", "ven.cotizacion.perdida", "ven.documento.confirmado", "ven.documento.saldo_actualizado",
                "ven.documento.pagado", "ven.documento.cancelado", "ven.devolucion.registrada", "ven.anticipo.recibido", "ven.anticipo.aplicado", "ven.anticipo.regresado", "ven.anticipo.devuelto",
            ],
            Constantes(typeof(EventosDeVentas)));
    }

    [Fact]
    public void AC_IT388_5_cada_permiso_de_tal_trae_los_roles_de_la_matriz_de_taller_y_solo_dos_admiten_limite()
    {
        // Literales de permisos.md §3.4 (SC-024, SC-025): rol → permiso con su límite («=0» es L sin cifra).
        var esperado = new Dictionary<string, string[]>
        {
            ["tal.cita.administrar"] = ["Administrador de empresa", "Gerente de sucursal", "Asesor de servicio", "Jefe de taller"],
            ["tal.orden.consultar"] = ["Administrador de empresa", "Gerente de sucursal", "Supervisor", "Vendedor", "Cajero", "Almacenista", "Administrativo", "Asesor de servicio", "Jefe de taller", "Mecánico", "Dirección (consulta)"],
            ["tal.orden.consultar_todas"] = ["Administrador de empresa", "Gerente de sucursal", "Supervisor", "Vendedor", "Cajero", "Almacenista", "Administrativo", "Asesor de servicio", "Jefe de taller", "Dirección (consulta)"],
            ["tal.importe.consultar"] = ["Administrador de empresa", "Gerente de sucursal", "Supervisor", "Vendedor", "Cajero", "Administrativo", "Asesor de servicio", "Jefe de taller", "Dirección (consulta)"],
            ["tal.diagnostico.registrar"] = ["Administrador de empresa", "Jefe de taller", "Mecánico"],
            ["tal.refaccion.solicitar"] = ["Administrador de empresa", "Asesor de servicio", "Jefe de taller", "Mecánico"],
            ["tal.refaccion.entregar"] = ["Administrador de empresa", "Gerente de sucursal", "Almacenista"],
            ["tal.refaccion.devolver"] = ["Administrador de empresa", "Almacenista", "Jefe de taller"],
            ["tal.actividad.registrar"] = ["Administrador de empresa", "Jefe de taller", "Mecánico"],
            ["tal.mano_obra.precio_bajo_minimo.autorizar"] = ["Administrador de empresa", "Gerente de sucursal", "Jefe de taller=0"],
            ["tal.entrega.sin_pago.autorizar"] = ["Administrador de empresa", "Gerente de sucursal"],
            ["tal.orden.cancelar"] = ["Administrador de empresa", "Asesor de servicio=0", "Jefe de taller"],
            ["tal.orden.cancelacion.autorizar"] = ["Administrador de empresa", "Gerente de sucursal", "Jefe de taller"],
            ["tal.consumo_no_cobrado.autorizar"] = ["Administrador de empresa", "Gerente de sucursal"],
        };
        string[] gerenteAsesorJefe = ["Administrador de empresa", "Gerente de sucursal", "Asesor de servicio", "Jefe de taller"];
        foreach (var codigo in new[] { "tal.orden.abrir", "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.orden.cerrar", "tal.orden.entregar", "tal.garantia.registrar" })
        {
            esperado[codigo] = gerenteAsesorJefe;
        }

        esperado["tal.asignacion.administrar"] = ["Administrador de empresa", "Gerente de sucursal", "Jefe de taller"];
        esperado["tal.calidad.liberar"] = ["Administrador de empresa", "Gerente de sucursal", "Jefe de taller"];

        var declarados = Modulo("tal").Declaracion.Permisos.ToDictionary(p => p.Codigo);
        Assert.Equal(esperado.Keys.Order(StringComparer.Ordinal), declarados.Keys.Order(StringComparer.Ordinal));
        foreach (var (codigo, roles) in esperado)
        {
            Assert.Equal(roles.Order(StringComparer.Ordinal), declarados[codigo].RolesDeOrigen.Order(StringComparer.Ordinal));
        }

        // El mecánico no ve todas las órdenes ni importes; el almacenista no ve importes (SPEC-TAL-001 §6.1 punto 2).
        Assert.DoesNotContain("Mecánico", declarados["tal.orden.consultar_todas"].RolesDeOrigen);
        Assert.DoesNotContain("Mecánico", declarados["tal.importe.consultar"].RolesDeOrigen);
        Assert.DoesNotContain("Almacenista", declarados["tal.importe.consultar"].RolesDeOrigen);
    }

    [Fact]
    public void AC_IT388_8_taller_no_referencia_a_pos_fin_com_fis_crm_ni_rep_y_el_nucleo_no_lo_referencia_a_el()
    {
        var modulos = Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend", "Modulos");
        var deTaller = Directory.EnumerateFiles(Path.Combine(modulos, "Taller"), "*.csproj", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).Where(l => l.Contains("ProjectReference", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(deTaller);
        foreach (var prohibido in new[] { "Caja", "Finanzas", "Compras", "Fiscal", "Crm", "Reportes" })
        {
            Assert.DoesNotContain(deTaller, l => l.Contains($"/{prohibido}/", StringComparison.Ordinal));
        }

        foreach (var nucleo in new[] { "Core", "Sincronizacion", "Terceros", "Catalogo", "Inventarios", "Compras", "Ventas", "Caja", "Finanzas", "Crm", "Reportes" })
        {
            // Única excepción (IT-581, DEC-265; SPEC-REP-001 §12): Reportes lee los indicadores por Taller.Contratos, y por ninguna otra cosa de Taller.
            var referencias = Directory.EnumerateFiles(Path.Combine(modulos, nucleo), "*.csproj", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).Where(l => l.Contains("Taller", StringComparison.Ordinal))
                .Where(l => !(nucleo == "Reportes" && l.Contains("/Taller/Taller.Contratos/Plataforma.Taller.Contratos.csproj\"", StringComparison.Ordinal)));
            Assert.Empty(referencias);
        }
    }

    [Fact]
    public void AC_IT388_6_la_regla_del_giro_admite_los_nombres_de_rol_solo_en_el_guion_de_roles_y_nada_mas()
    {
        // Literales propios (L4): la lista exacta de lo exento.
        Assert.Equal(["core/0016_roles_semilla_de_la_segunda_entrega.sql"], ReglasArquitectura.RolesDeOrigenDelGiro.Select(r => r.Archivo));
        Assert.Equal(["Jefe de taller", "Mecánico"], ReglasArquitectura.RolesDeOrigenDelGiro.Single().Nombres);
        var carpeta = Directory.CreateTempSubdirectory("giro-it388-").FullName;
        Directory.CreateDirectory(Path.Combine(carpeta, "core"));
        try
        {
            File.WriteAllText(Path.Combine(carpeta, "core", "0016_roles_semilla_de_la_segunda_entrega.sql"), "SELECT 'Jefe de taller', 'Mecánico';");
            Assert.True(ReglasArquitectura.ArchivosSinGiro(carpeta).Cumple);

            // El mismo nombre de archivo fuera de core/ no queda exento.
            File.WriteAllText(Path.Combine(carpeta, "0016_roles_semilla_de_la_segunda_entrega.sql"), "SELECT 'Mecánico';");
            Assert.False(ReglasArquitectura.ArchivosSinGiro(carpeta).Cumple);
            File.Delete(Path.Combine(carpeta, "0016_roles_semilla_de_la_segunda_entrega.sql"));

            // Otra mención del giro en el mismo guion, o los mismos nombres en otro archivo, siguen fallando.
            File.WriteAllText(Path.Combine(carpeta, "core", "0016_roles_semilla_de_la_segunda_entrega.sql"), "-- el taller\nSELECT 'Jefe de taller';");
            Assert.False(ReglasArquitectura.ArchivosSinGiro(carpeta).Cumple);
            File.WriteAllText(Path.Combine(carpeta, "core", "0016_roles_semilla_de_la_segunda_entrega.sql"), "SELECT 1;");
            File.WriteAllText(Path.Combine(carpeta, "core", "0099_otro.sql"), "SELECT 'Mecánico';");
            Assert.False(ReglasArquitectura.ArchivosSinGiro(carpeta).Cumple);
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    private static IReadOnlyList<string> Constantes(Type tipo) =>
        [.. tipo.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!)];

    private static IReadOnlyList<string> Metodos(Type tipo) => [.. tipo.GetMethods().Select(m => m.Name)];

    [Fact]
    public void Los_contratos_de_finanzas_tienen_las_firmas_de_spec_fin_001()
    {
        Assert.Equal(["ConsultarDisponibleAsync", "ValidarYCrearDocumentoAsync", "FijarFolioAsync", "SaldoDeDocumentoAsync", "ReducirSaldoDeDocumentoAsync", "DeclararAbonosASaldoFavorAsync", "CancelarDocumentoPorCobrarAsync"], Metodos(typeof(ICredito)));
        Assert.Equal(["RegistrarAsync", "AplicarAsync", "RevertirAplicacionAsync", "ConsultarAsync"], Metodos(typeof(ISaldosFavor)));
        Assert.Equal(["RegistrarAsync", "RevertirAsync"], Metodos(typeof(IAbonos)));
        Assert.Equal(
            ["abonoId", "motivoId", "autorizacionId", "origen", "fechaOperacion", "cancelacion", "version"],
            typeof(IAbonos).GetMethod("RevertirAsync")!.GetParameters().Select(p => p.Name));
        Assert.Equal(
            ["documentoVentaId", "serie", "numero", "fecha", "folio", "cancelacion"],
            typeof(ICredito).GetMethod("FijarFolioAsync")!.GetParameters().Select(p => p.Name));
        // Un documento sin cuenta por cobrar es un error tipado, no una excepción (Resultado<…>).
        Assert.All(
            new[] { typeof(ICredito).GetMethod("ReducirSaldoDeDocumentoAsync")!, typeof(ICredito).GetMethod("CancelarDocumentoPorCobrarAsync")!, typeof(ISaldosFavor).GetMethod("RevertirAplicacionAsync")! },
            m => Assert.StartsWith("Resultado`1", m.ReturnType.GetGenericArguments()[0].Name, StringComparison.Ordinal));
        Assert.Equal(
            ["terceroId", "documentoVentaId", "importe", "fechaOperacion", "autorizacionId", "cancelacion"],
            typeof(ICredito).GetMethod("ValidarYCrearDocumentoAsync")!.GetParameters().Select(p => p.Name));
    }

    [Fact]
    public void Los_contratos_de_ventas_tienen_las_firmas_de_spec_ven_001_a_003()
    {
        Assert.Equal(["CalcularAsync"], Metodos(typeof(ICalculoPrecios)));
        Assert.Equal(["ConfirmarAsync"], Metodos(typeof(IConfirmacionVentas)));
        Assert.Equal(["AplicarAsync", "RevertirAsync"], Metodos(typeof(IPagosDeDocumento)));
        Assert.Equal(["ObtenerAsync", "PendientesDeCobroAsync", "ContarPendientesDeCobroAsync"], Metodos(typeof(IConsultaDeDocumentos)));
        Assert.Equal(["CancelarAsync"], Metodos(typeof(ICancelacionDeVentas)));
        Assert.Equal(["CalcularAsync", "RegistrarAsync"], Metodos(typeof(IDevolucionDeVentas)));
        Assert.Equal(["RecibirAsync", "AplicarAsync", "DevolverAsync", "ConsultarAsync"], Metodos(typeof(IAnticipos)));
        Assert.Equal(["CrearAsync"], Metodos(typeof(IDocumentosPorOrigen)));
        Assert.Equal(["PuedeCancelarAsync"], Metodos(typeof(IRestriccionesDeDocumento)));
        Assert.Equal(["pagoId", "importe"], typeof(IPagosDeDocumento).GetMethod("AplicarAsync")!.GetParameters().Skip(1).Take(2).Select(p => p.Name));
    }

    [Fact]
    public void El_contrato_de_automotriz_tiene_la_firma_de_spec_aut_001()
    {
        Assert.Equal(
            ["EvaluarAsync", "EvaluarVariosAsync", "PartesCompatiblesAsync", "ConfiguracionDeUnidadAsync", "DescribirConfiguracionAsync", "AlternativasAsync"],
            Metodos(typeof(ICompatibilidad)));
        Assert.Equal(["Aplica", "Verificar", "SinAplicacion"], Enum.GetNames<EstadoDeCompatibilidad>());
    }

    [Fact]
    public void Los_enumerados_de_los_contratos_de_ventas_tienen_los_valores_de_las_especificaciones()
    {
        Assert.Equal(["AutorizarNegativo"], Enum.GetNames<DecisionDeFaltante>());
        Assert.Equal(["Vendible", "NoVendible", "NoReingresa"], Enum.GetNames<DestinoDeDevolucion>());
        Assert.Equal(["Reembolso", "SaldoFavor"], Enum.GetNames<ResolucionDeDevolucion>());
        Assert.Equal(["Principal", "Complementario"], Enum.GetNames<ClaseDeDocumento>());
        Assert.Equal(["Vigente", "Aplicado", "Devuelto"], Enum.GetNames<EstadoDeAnticipo>());
        Assert.Equal(["SaldoFavor", "Cambio"], Enum.GetNames<ExcedenteDeAbono>());
    }
}
