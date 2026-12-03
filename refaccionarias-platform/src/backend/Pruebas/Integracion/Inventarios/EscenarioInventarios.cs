using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Ayudas de las pruebas de INV: usuarios con permisos, altas por HTTP y llamadas a los contratos en proceso con una sesión real. Los datos son ficticios.</summary>
internal static class EscenarioInventarios
{
    public static readonly string[] PermisosDeInv =
    [
        PermisosDeInventarios.ExistenciaConsultar, PermisosDeInventarios.MovimientoRegistrar, PermisosDeInventarios.ReservaLiberar, PermisosDeInventarios.NegativoAutorizar,
        PermisosDeInventarios.ConteoEjecutar, PermisosDeInventarios.AjusteSolicitar, PermisosDeInventarios.AjusteAutorizar,
        PermisosDeInventarios.TraspasoSolicitar, PermisosDeInventarios.TraspasoAutorizar, PermisosDeInventarios.TraspasoRecibir,
    ];

    public static readonly string[] Todos =
    [
        .. EscenarioCatalogo.TodosLosPermisos, .. PermisosDeInv, PermisosDeCore.SucursalAdministrar, PermisosDeCore.ParametroEditar, PermisosDeCore.FolioAdministrar,
    ];

    public static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "200000", ["Plataforma:Sesion:VidaRenovacionMinutos"] = "300000" };

    /// <summary>Un usuario con todos los permisos de INV y de CAT (sin tope de autorización) y su token.</summary>
    public static async Task<string> AdminAsync(this EscenarioDeSesion e, string nombre = "admin") => await e.UsuarioAsync(nombre, Todos);

    /// <summary>Un usuario con los permisos dados y, para <c>inv.ajuste.autorizar</c>, el límite dado (nulo, sin tope).</summary>
    public static async Task<string> UsuarioConLimiteAsync(this EscenarioDeSesion e, string nombre, IEnumerable<string> permisos, decimal? limiteDeAjuste)
    {
        var lista = permisos.ToList();
        var creado = await e.EnOperacionAsync(s => s.GetRequiredService<CrearUsuario>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, nombre, "Persona " + nombre, EscenarioDeSesion.Contrasena, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(creado.EsCorrecto, creado.Error?.Mensaje);
        var concesiones = lista.Select(p => new ConcesionSolicitada(p, p == PermisosDeInventarios.AjusteAutorizar ? limiteDeAjuste : null)).ToList();
        var rol = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, new DatosDeRol("rol-" + nombre, concesiones), SolicitanteDePrueba.Con(lista), OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var asignada = await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, creado.Valor.Id, rol.Id, TipoDeAlcance.Empresa, EscenarioDeSesion.EmpresaId, SolicitanteDePrueba.Con(lista), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        await e.LiberarDelCambioDeContrasenaAsync(creado.Valor.Id);
        return await e.TokenDeAsync(nombre);
    }

    public static async Task<string> AlmacenAsync(this EscenarioDeSesion e, string token, string clave = "PRINCIPAL", string tipo = "vendible")
    {
        var r = await e.PublicarAsync("/api/v1/inv/almacenes", token, new { clave, nombre = "Almacén " + clave, tipo });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public static async Task<string> MotivoAsync(this EscenarioDeSesion e, string token, string clave = "MOT")
    {
        var r = await e.PublicarAsync("/api/v1/core/catalogos/motivos", token, new { clave, descripcion = "Motivo " + clave, tipo = "inventario" });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public static async Task SerieAsync(this EscenarioDeSesion e, string token, string tipoDocumento)
    {
        var r = await e.PublicarAsync("/api/v1/core/series", token, new { tipoDocumento, prefijo = tipoDocumento[4..6].ToUpperInvariant() + "-", siguiente = 1, longitud = 5 });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }

    public static async Task NegativoPermitidoAsync(this EscenarioDeSesion e, string token, bool permitido)
    {
        var r = await e.ReemplazarAsync("/api/v1/core/parametros/inv.negativo_permitido", token, new { nivel = "sucursal", valor = permitido });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    /// <summary>Un producto de prueba que maneja existencias, con la unidad dada.</summary>
    public static Task<string> ProductoAsync(this EscenarioDeSesion e, string token, string unidad, string codigo) => e.ConceptoOkAsync(token, unidad, codigo, 1m);

    /// <summary>
    /// Corre <paramref name="trabajo"/> como una petición del usuario del token: la sesión validada, en una operación con su transacción (confirma si el resultado es
    /// correcto y revierte si no). Cada llamada tiene su propio alcance y su propia conexión, como una petición.
    /// </summary>
    public static Task<TResultado> ComoAsync<TResultado>(this EscenarioDeSesion e, string token, Func<IServiceProvider, Task<TResultado>> trabajo)
        where TResultado : Resultado =>
        e.EnOperacionAsync(async s =>
        {
            var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(token, CancellationToken.None);
            Assert.True(sesion.EsCorrecto, sesion.Error?.Mensaje);
            return await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(ct => trabajo(s), CancellationToken.None);
        });

    public static OrigenDocumento Linea(string tipo = "com.recepcion_linea") => new(tipo, Guid.NewGuid(), Guid.NewGuid());

    public static Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> EntradaAsync(
        this EscenarioDeSesion e, string token, string concepto, string almacen, decimal cantidad, decimal costo, OrigenDocumento? origen = null, string tipo = "entrada_compra") =>
        e.ComoAsync(token, s => s.GetRequiredService<IMovimientosPorDocumento>().RegistrarEntradasAsync(
            [new EntradaDeInventario(origen ?? Linea(), tipo, Guid.Parse(concepto), Guid.Parse(almacen), cantidad, costo)], CancellationToken.None));

    public static Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> SalidaAsync(
        this EscenarioDeSesion e, string token, string concepto, string almacen, decimal cantidad, OrigenDocumento? origen = null, Guid? autorizacionId = null, string tipo = "salida_venta") =>
        e.ComoAsync(token, s => s.GetRequiredService<IMovimientosPorDocumento>().RegistrarSalidasAsync(
            [new SalidaDeInventario(origen ?? Linea("ven.documento_linea"), tipo, Guid.Parse(concepto), Guid.Parse(almacen), cantidad, autorizacionId)], CancellationToken.None));

    public static Task<decimal> ExistenciaAsync(this EscenarioDeSesion e, string concepto, string almacen) =>
        e.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo WHERE concepto_id = UUID_TO_BIN('{concepto}') AND almacen_id = UUID_TO_BIN('{almacen}')");

    public static Task<decimal> ReservadoAsync(this EscenarioDeSesion e, string concepto, string almacen) =>
        e.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(reservado), 0) FROM inv_saldo WHERE concepto_id = UUID_TO_BIN('{concepto}') AND almacen_id = UUID_TO_BIN('{almacen}')");

    public static async Task<decimal?> CostoAsync(this EscenarioDeSesion e, string concepto)
    {
        var texto = await e.ConsultarEscalarAsync<string>($"SELECT COALESCE(CAST(costo_promedio AS CHAR), 'nulo') FROM inv_costo WHERE concepto_id = UUID_TO_BIN('{concepto}')");
        return texto == "nulo" ? null : decimal.Parse(texto, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Los movimientos del libro deben sumar el saldo y lo reservado, las reservas activas pendientes, y los negativos y la verificación deben cuadrar (BR-INV-002).</summary>
    public static async Task AssertSaldosIgualesALosMovimientosAsync(this EscenarioDeSesion e)
    {
        var diferencias = await e.ConsultarEscalarAsync<long>(
            "SELECT COUNT(*) FROM inv_saldo s WHERE s.existencia <> COALESCE((SELECT SUM(m.sentido * m.cantidad) FROM inv_movimiento m WHERE m.concepto_id = s.concepto_id AND m.almacen_id = s.almacen_id), 0) "
            + "OR s.reservado <> COALESCE((SELECT SUM(r.cantidad - r.cantidad_consumida) FROM inv_reserva r WHERE r.concepto_id = s.concepto_id AND r.almacen_id = s.almacen_id AND r.estado = 'activa'), 0)");
        Assert.Equal(0, diferencias);
    }

    /// <summary>IT-034 (DEC-137): lo que ve quien resuelve una autorización nunca lleva el costo, ni como número ni como etiqueta.</summary>
    public static void AssertSinCosto(string texto, string costoDistintivo)
    {
        Assert.DoesNotContain(costoDistintivo, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(costoDistintivo.Replace('.', ','), texto, StringComparison.Ordinal);
        Assert.DoesNotContain("costo", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("margen", texto, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Costo que ningún otro valor de las pruebas de inventario usa: si aparece en un texto, salió de un costo.</summary>
    public const string CostoDistintivo = "73.17";
}
