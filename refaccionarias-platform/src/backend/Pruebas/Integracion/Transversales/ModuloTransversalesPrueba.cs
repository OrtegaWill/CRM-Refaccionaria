using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

internal sealed record PeticionDeDescuento(Guid DocumentoId, decimal Valor, Guid? AutorizacionId, string? Unidad = null);

internal sealed record PeticionDeDocumento(bool Falla);

/// <summary>
/// Módulo que solo existe en pruebas y hace lo que harían VEN o INV con los contratos de SPEC-CORE-002: pedir una autorización cuando un
/// descuento pasa del límite del usuario, y crear un «documento» con folio, evento e idempotencia. Los datos son ficticios.
/// </summary>
internal sealed class ModuloTransversalesPrueba : IModulo
{
    public const string Aplicar = "pruebat.descuento.aplicar";
    public const string Autorizar = "pruebat.descuento.autorizar";
    public const string CrearDocumento = "pruebat.documento.crear";
    public const string CargarArchivo = "pruebat.archivo.cargar";
    public const string LeerArchivo = "pruebat.archivo.leer";
    public const string TipoDeFolio = "pruebat-documento";
    public const decimal LimiteDelUsuario = 5m;

    public ModuloDeclaracion Declaracion { get; } = new(
        "pruebat",
        [],
        [Aplicar, new PermisoDeclarado(Autorizar, "Autorizar descuentos de prueba", AdmiteLimite: true), CrearDocumento, CargarArchivo, LeerArchivo]);

    // Los módulos de prueba se suman por inyección y no registran servicios por sí mismos: EscenarioTransversal registra EntidadDePrueba.
    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        grupo.MapPost(
            "/descuento",
            async (PeticionDeDescuento peticion, IConexionOperacion operacion, IAutorizaciones autorizaciones, CancellationToken ct) =>
            {
                Guid? autorizacionUsada = null;
                ResolucionDeAutorizacion? resolucion = null;
                var resultado = await operacion.EjecutarAsync(
                    async c =>
                    {
                        if (peticion.Valor > LimiteDelUsuario)
                        {
                            var r = await autorizaciones.ExigirAsync(
                                new PeticionDeAutorizacion(Autorizar, "documento", peticion.DocumentoId, peticion.Valor, peticion.Unidad == "importe" ? UnidadDeValor.Importe : UnidadDeValor.Porcentaje, LimiteDelUsuario, true, peticion.AutorizacionId), c);
                            if (!r.EsCorrecto)
                            {
                                return Resultado.Fallo(r.Error!);
                            }

                            autorizacionUsada = r.Valor;
                            // IT-034: quién la resolvió se lee dentro de la misma transacción en que se consumió.
                            resolucion = await autorizaciones.ResolucionAsync(r.Valor, c);
                        }

                        return Resultado.Correcto();
                    },
                    ct);
                return resultado.EsCorrecto
                    ? Results.Json(new { aplicado = true, autorizacionId = autorizacionUsada, resolucion })
                    : Results.Json(new { codigo = resultado.Error!.Codigo }, statusCode: StatusCodes.Status422UnprocessableEntity);
            }).ConPermiso(Aplicar).Idempotente();

        grupo.MapGet(
            "/resolucion/{id:guid}",
            async (Guid id, IAutorizaciones autorizaciones, CancellationToken ct) => Results.Json(new { resolucion = await autorizaciones.ResolucionAsync(id, ct) }))
            .ConPermiso(Aplicar);

        grupo.MapGet(
            "/fecha-local",
            async (DateTimeOffset instante, IZonaDeLaSucursal zona, CancellationToken ct) =>
                Results.Json(new { zona = await zona.ZonaHorariaAsync(ct), fecha = (await zona.FechaLocalAsync(instante, ct)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }))
            .ConPermiso(Aplicar);

        grupo.MapPost(
            "/documento",
            async (PeticionDeDocumento peticion, IContextoOperacion contexto, IConexionOperacion operacion, IFolios folios, IEventos eventos, CancellationToken ct) =>
            {
                var sesion = contexto.SesionRequerida;
                string? texto = null;
                var resultado = await operacion.EjecutarAsync(
                    async c =>
                    {
                        var folio = await folios.SiguienteAsync(sesion.SucursalId, TipoDeFolio, c);
                        if (!folio.EsCorrecto)
                        {
                            return Resultado.Fallo(folio.Error!);
                        }

                        texto = folio.Valor.Texto;
                        _ = await eventos.PublicarAsync(
                            new EventoNuevo(sesion.EmpresaId, sesion.SucursalId, "pruebat.documento.creado", 1, $"{{\"folio\":\"{texto}\"}}", DateTimeOffset.UtcNow), c);
                        return peticion.Falla ? Resultado.Fallo(new ErrorRegla("pruebat.falla", "Falla pedida por la prueba.")) : Resultado.Correcto();
                    },
                    ct);
                return resultado.EsCorrecto
                    ? Results.Json(new { folio = texto }, statusCode: StatusCodes.Status201Created)
                    : Results.Json(new { codigo = resultado.Error!.Codigo }, statusCode: StatusCodes.Status422UnprocessableEntity);
            }).ConPermiso(CrearDocumento).Idempotente();
    }

    internal sealed class EntidadDePrueba : IEntidadConArchivos
    {
        public string Entidad => "pruebat-documento";

        public AlcanceDeArchivos Alcance => AlcanceDeArchivos.Sucursal;

        public string PermisoDeCarga => CargarArchivo;

        public string PermisoDeLectura => LeerArchivo;

        public Task<bool> ExisteAsync(Guid empresaId, Guid entidadId, CancellationToken cancelacion) => Task.FromResult(true);
    }

    /// <summary>Entidad de prueba de nivel empresa (DEC-212, N-11): su archivo se ve desde cualquier sucursal de la empresa.</summary>
    internal sealed class EntidadDeEmpresaDePrueba : IEntidadConArchivos
    {
        public string Entidad => "pruebat-ficha";

        public AlcanceDeArchivos Alcance => AlcanceDeArchivos.Empresa;

        public string PermisoDeCarga => CargarArchivo;

        public string PermisoDeLectura => LeerArchivo;

        public Task<bool> ExisteAsync(Guid empresaId, Guid entidadId, CancellationToken cancelacion) => Task.FromResult(true);
    }
}

/// <summary>Procesos abiertos de un módulo, que la prueba llena a mano.</summary>
internal sealed class ProcesosAbiertosDePrueba(string modulo) : IProcesosAbiertos
{
    public string Modulo { get; } = modulo;

    public List<string> Descripciones { get; } = [];

    public Task<IReadOnlyList<string>> DescribirAsync(Guid empresaId, CancellationToken cancelacion) => Task.FromResult<IReadOnlyList<string>>([.. Descripciones]);
}

/// <summary>Escenario de SPEC-CORE-002: el de sesión con el módulo de prueba, un reloj que se mueve y ayudas para armar usuarios con permisos y límites.</summary>
internal static class EscenarioTransversal
{
    /// <summary>Todo permiso que los módulos registrados del producto entregan al rol semilla de administrador (por nombre, literal propio).</summary>
    public static IReadOnlyList<string> PermisosDeLaSemilla { get; } =
    [
        .. Plataforma.Anfitrion.Sucursal.ModulosDeSucursal.DelProducto
            .SelectMany(m => m.Declaracion.Permisos)
            .Where(p => p.RolesDeOrigen.Contains("Administrador de empresa"))
            .Select(p => p.Codigo)
            .Distinct(),
    ];

    public static readonly string[] PermisosDeCore002 =
    [
        PermisosDeCore.BitacoraConsultar, PermisosDeCore.ParametroEditar, PermisosDeCore.FolioAdministrar, PermisosDeCore.ModuloHabilitar, PermisosDeCore.RespaldoConsultar,

        // Desde IT-023 el rol semilla trae también los permisos de los demás módulos registrados: quien lo copia o lo asigna los necesita
        // (control de escalada, DEC-091). Salen de las declaraciones de los módulos del producto, no de una lista a mano. Los de SYN también,
        // salvo administrar PC, que las pruebas nombran aparte (IT-406 agregó cuatro syn.* al rol semilla, D-01).
        .. PermisosDeLaSemilla.Where(p => !p.StartsWith("core.", StringComparison.Ordinal) && p != Plataforma.Sincronizacion.Contratos.PermisosDeSincronizacion.DispositivoAdministrar),
    ];

    public static Task<EscenarioDeSesion> CrearAsync(
        Plataforma.Pruebas.Integracion.Base.MySqlDesechable mysql,
        string rutaMigraciones,
        IReadOnlyDictionary<string, string?>? ajustes = null,
        Action<IServiceCollection>? servicios = null) =>
        EscenarioDeSesion.CrearAsync(
            mysql,
            rutaMigraciones,
            ajustes,
            [new ModuloTransversalesPrueba()],
            s =>
            {
                s.AddSingleton<IEntidadConArchivos>(new ModuloTransversalesPrueba.EntidadDePrueba());
                s.AddSingleton<IEntidadConArchivos>(new ModuloTransversalesPrueba.EntidadDeEmpresaDePrueba());
                servicios?.Invoke(s);
            });

    /// <summary>Un administrador con los permisos de CORE-002 y sesión abierta.</summary>
    public static Task<(UsuarioDto Usuario, RolDetalleDto Rol, string Token)> AdminCore002Async(this EscenarioDeSesion e, string nombre = "admin") =>
        e.AdministradorConSesionAsync(nombre, null, [.. PermisosDeCore002, ModuloTransversalesPrueba.CrearDocumento, ModuloTransversalesPrueba.CargarArchivo, ModuloTransversalesPrueba.LeerArchivo]);

    /// <summary>Un usuario con un rol propio que concede los permisos dados, cada uno con su límite, asignado a toda la empresa.</summary>
    public static async Task<(UsuarioDto Usuario, string Token)> UsuarioConLimitesAsync(this EscenarioDeSesion e, string nombre, params (string Permiso, decimal? Limite)[] permisos)
    {
        foreach (var (permiso, limite) in permisos)
        {
            await e.SembrarPermisoDePruebaAsync(permiso, limite is not null);
        }

        var empresa = EscenarioDeSesion.EmpresaId;
        var usuario = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearUsuario>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, empresa, nombre, "Persona " + nombre, EscenarioDeSesion.Contrasena, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var solicitante = SolicitanteDePrueba.Con(permisos.Select(p => p.Permiso));
        var rol = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, empresa, new DatosDeRol("rol-" + nombre, [.. permisos.Select(p => new ConcesionSolicitada(p.Permiso, p.Limite))]), solicitante, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var asignada = await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, empresa, usuario.Id, rol.Id, TipoDeAlcance.Empresa, empresa, solicitante, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        await e.LiberarDelCambioDeContrasenaAsync(usuario.Id);
        return (usuario, await e.TokenDeAsync(nombre));
    }

    public static Task<RespuestaHttp> ConClaveAsync(this EscenarioDeSesion e, HttpMethod metodo, string ruta, string token, object cuerpo, string clave) =>
        e.EnviarAsync(metodo, ruta, token, cuerpo, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", clave));

    public static string RutaBase => "/api/v1/";
}
