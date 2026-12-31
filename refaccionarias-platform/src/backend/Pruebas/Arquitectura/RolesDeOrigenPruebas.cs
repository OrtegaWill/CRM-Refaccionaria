using System.Globalization;
using Plataforma.Anfitrion.Sucursal;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// Roles semilla de origen (IT-053; permisos.md §2 y §3; DEC-053, DEC-099). Lo que cada módulo declara en <c>RolesSemilla</c> debe coincidir con la matriz
/// del documento, que esta prueba lee. Las diferencias aceptadas están nombradas aquí y en el reporte de la iteración:
/// (1) un permiso de la matriz sin código en el servidor no se siembra; (2) «L» sobre un permiso que no admite límite no se siembra (no hay cómo
/// expresar el tope y el más restrictivo es no darlo); (3) los permisos de <c>core</c> y los que exigen alcance de empresa solo los traen los roles
/// de empresa que la matriz nombra, nunca uno de sucursal (DEC-099); (4) el Administrador de empresa conserva lo que ya traía, que es más que la
/// matriz (la instalación y sus pruebas lo operan). Los roles de taller (AS, JT y ME) los trae core/0016 (IT-388).
/// </summary>
public sealed class RolesDeOrigenPruebas
{
    private const string Admin = "Administrador de empresa";

    private static readonly string[] Columnas = ["AE", "GS", "SU", "VE", "CA", "AL", "CO", "AD", "AS", "JT", "ME", "DI"];

    private static readonly Dictionary<string, string> Nombres = new()
    {
        ["GS"] = "Gerente de sucursal",
        ["SU"] = "Supervisor",
        ["VE"] = "Vendedor",
        ["CA"] = "Cajero",
        ["AL"] = "Almacenista",
        ["CO"] = "Comprador",
        ["AD"] = "Administrativo",
        ["AS"] = "Asesor de servicio",
        ["JT"] = "Jefe de taller",
        ["ME"] = "Mecánico",
        ["DI"] = "Dirección (consulta)",
    };

    private static readonly HashSet<string> DeEmpresa = ["CO", "AD", "DI"];

    private static string RutaDeLaMatriz()
    {
        var carpeta = new DirectoryInfo(AppContext.BaseDirectory);
        while (carpeta is not null)
        {
            foreach (var relativa in new[] { "refaccionarias-platform/docs/02-requirements/permisos.md", "docs/02-requirements/permisos.md" })
            {
                var candidata = Path.Combine(carpeta.FullName, relativa);
                if (File.Exists(candidata))
                {
                    return candidata;
                }
            }

            carpeta = carpeta.Parent;
        }

        throw new FileNotFoundException("No se encontró permisos.md subiendo desde " + AppContext.BaseDirectory);
    }

    /// <summary>Permiso → columna → celda (S, L, A, C, P o vacía), leído de las tablas de §3.</summary>
    private static Dictionary<string, Dictionary<string, string>> Matriz()
    {
        var matriz = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var linea in File.ReadLines(RutaDeLaMatriz()))
        {
            if (!linea.StartsWith("| `", StringComparison.Ordinal))
            {
                continue;
            }

            var fin = linea.IndexOf('`', 3);
            var codigo = linea[3..fin];
            var celdas = linea[(linea.IndexOf('|', fin) + 1)..].TrimEnd().TrimEnd('|').Split('|').Select(c => c.Trim()).ToArray();
            if (celdas.Length == Columnas.Length)
            {
                matriz[codigo] = Columnas.Zip(celdas).ToDictionary(p => p.First, p => p.Second);
            }
        }

        return matriz;
    }

    private static Dictionary<string, (Plataforma.Compartido.Modulos.PermisoDeclarado Permiso, IReadOnlyList<(string Rol, string? Limite)> Roles)> Declarados() =>
        ModulosDeSucursal.Todos.SelectMany(m => m.Declaracion.Permisos).ToDictionary(
            p => p.Codigo,
            p => (p, (IReadOnlyList<(string, string?)>)[.. p.RolesDeOrigen.Select(r => r.Contains('=', StringComparison.Ordinal) ? (r[..r.LastIndexOf('=')], (string?)r[(r.LastIndexOf('=') + 1)..]) : (r, null))]));

    /// <summary>Lo que la matriz y las diferencias aceptadas dan a un rol sobre un permiso declarado: nada, sin límite o con límite 0.</summary>
    private static string? Esperado(string codigo, string rol, string celda, Plataforma.Compartido.Modulos.PermisoDeclarado permiso)
    {
        if (celda.Length == 0 || codigo.StartsWith("core.", StringComparison.Ordinal) || (celda == "L" && !permiso.AdmiteLimite))
        {
            return null;
        }

        if (permiso.ExigeAlcanceDeEmpresa && !DeEmpresa.Contains(rol))
        {
            return null;
        }

        return celda == "L" ? "0" : "";
    }

    [Fact]
    public void AC_IT053_5_cada_rol_semilla_trae_exactamente_lo_que_dice_la_matriz_de_permisos_md()
    {
        var matriz = Matriz();
        var declarados = Declarados();
        Assert.True(matriz.Count > 80, "La matriz debe leerse completa del documento.");
        foreach (var (codigo, (permiso, roles)) in declarados)
        {
            foreach (var (columna, nombre) in Nombres)
            {
                var celda = matriz.TryGetValue(codigo, out var fila) ? fila[columna] : "";
                var esperado = Esperado(codigo, columna, celda, permiso);
                var real = roles.Where(r => r.Rol == nombre).ToList();
                if (esperado is null)
                {
                    Assert.True(real.Count == 0, $"{nombre} no debe traer {codigo} (celda «{celda}»).");
                }
                else
                {
                    Assert.True(real.Count == 1 && (real[0].Limite ?? "") == esperado, $"{nombre} debe traer {codigo} con límite «{esperado}» (celda «{celda}»).");
                }
            }

            // El administrador conserva lo que ya traía y nunca se le quita; la matriz es un mínimo para él.
            Assert.Contains(roles, r => r.Rol == Admin && r.Limite is null);
            Assert.DoesNotContain(roles, r => !Nombres.ContainsValue(r.Rol) && r.Rol != Admin);
        }
    }

    [Fact]
    public void AC_IT053_3_vendedor_cajero_y_almacenista_no_ven_costos_porque_la_matriz_no_se_los_da()
    {
        var costo = Declarados()["cat.costo.consultar"].Roles.Select(r => r.Rol).ToList();
        Assert.DoesNotContain("Vendedor", costo);
        Assert.DoesNotContain("Cajero", costo);
        Assert.DoesNotContain("Almacenista", costo);
        Assert.Contains("Administrativo", costo);
    }

    [Fact]
    public void AC_IT053_2_el_cajero_no_autoriza_diferencias_de_caja_y_el_supervisor_si()
    {
        var roles = Declarados()["pos.corte.autorizar_diferencia"].Roles.Select(r => r.Rol).ToList();
        Assert.DoesNotContain("Cajero", roles);
        Assert.Contains("Supervisor", roles);
        Assert.Contains("Supervisor", Declarados()["pos.corte.realizar"].Roles.Select(r => r.Rol));
    }

    [Fact]
    public void CP_POS_DEC234_el_cajero_no_autoriza_retiros_y_el_administrador_el_gerente_y_el_supervisor_si()
    {
        var roles = Declarados()["pos.movimiento.autorizar_retiro"].Roles.Select(r => r.Rol).ToList();
        Assert.DoesNotContain("Cajero", roles);
        Assert.Equal(["Administrador de empresa", "Gerente de sucursal", "Supervisor"], roles.Order(StringComparer.Ordinal));
        Assert.Contains("Cajero", Declarados()["pos.movimiento.registrar"].Roles.Select(r => r.Rol));
    }

    [Fact]
    public void AC_IT053_4_los_permisos_de_core_solo_los_trae_el_administrador_de_empresa()
    {
        // IT-609: los dos permisos de emergencia los traen el Gerente de sucursal y el Cajero, como manda permisos.md (SC-036).
        // IT-704: syn.version.confirmar lo trae también el Gerente de sucursal (DEC-286).
        string[] deEmergencia = ["syn.emergencia.activar", "syn.emergencia.operar"];
        // IT-736: syn.version.confirmar queda acotado a los roles exactos de permisos.md (DEC-286); no entra en la lista libre.
        Assert.Equal(["Administrador de empresa", "Gerente de sucursal"], Declarados()["syn.version.confirmar"].Roles.Select(r => r.Rol).Order(StringComparer.Ordinal));
        deEmergencia = [.. deEmergencia, "syn.version.confirmar"];

        // IT-1324 (DEC-346): los dos del salto de folios son locales, con los roles exactos de permisos.md: quien firma no incluye al Supervisor.
        Assert.Equal(["Administrador de empresa", "Gerente de sucursal", "Supervisor"], Declarados()["syn.salto_folios.solicitar"].Roles.Select(r => r.Rol).Order(StringComparer.Ordinal));
        Assert.Equal(["Administrador de empresa", "Gerente de sucursal"], Declarados()["syn.salto_folios.firmar"].Roles.Select(r => r.Rol).Order(StringComparer.Ordinal));
        deEmergencia = [.. deEmergencia, "syn.salto_folios.solicitar", "syn.salto_folios.firmar"];
        foreach (var (codigo, (_, roles)) in Declarados().Where(d => (d.Key.StartsWith("core.", StringComparison.Ordinal) || d.Key.StartsWith("syn.", StringComparison.Ordinal))
            && !deEmergencia.Contains(d.Key)))
        {
            Assert.True(roles.All(r => r.Rol == Admin), $"{codigo} solo lo trae el administrador.");
        }
    }

    [Fact]
    public void AC_IT053_3_ningun_limite_de_origen_es_distinto_de_cero_y_solo_los_permisos_con_limite_lo_llevan()
    {
        foreach (var (codigo, (permiso, roles)) in Declarados())
        {
            foreach (var (_, limite) in roles.Where(r => r.Limite is not null))
            {
                Assert.Equal(0m, decimal.Parse(limite!, CultureInfo.InvariantCulture));
                Assert.True(permiso.AdmiteLimite, codigo);
            }
        }
    }
}
