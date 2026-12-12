using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>Una segunda terminal, de la otra sucursal de la misma empresa: la sucursal de la sesión sale de la terminal (BR-CORE-002). Datos ficticios.</summary>
internal static class SegundaSucursal
{
    public const string Terminal = "terminal-de-la-segunda-sucursal";

    public static readonly Guid DispositivoId = Guid.Parse("00000000-0000-7000-8000-00000000f0d2");

    /// <summary>Crea un usuario con alcance de empresa y abre su sesión en la terminal de la segunda sucursal.</summary>
    public static async Task<string> UsuarioEnLaSegundaSucursalAsync(this EscenarioDeSesion e, string nombre, params string[] permisos)
    {
        e.Verificador.Conocer(Terminal, new(DispositivoId, EscenarioDeSesion.OtraSucursalId, EstadoDeDispositivo.Activo));
        // El canal exige saber el tipo de la PC (BR-SYN-003): se da de alta como una de administración, activa y de la segunda sucursal.
        await e.EjecutarAsync(
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en) VALUES "
            + $"(UUID_TO_BIN('{DispositivoId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), 'PC de la segunda', 'administracion', 'activa', "
            + "'{\"crv\":\"P-256\",\"kty\":\"EC\",\"x\":\"x\",\"y\":\"y\"}', " + $"{e.AhoraSql()}, {e.AhoraSql()})");
        _ = await e.CrearUsuarioConRolAsync(nombre, permisos);
        var inicio = await e.IniciarAsync(nombre, dispositivo: Terminal);
        Assert.True(inicio.EsCorrecto && inicio.Valor.Sesion is not null, inicio.Error?.Mensaje);
        return inicio.Valor.Sesion!.Tokens.TokenAcceso;
    }

    public static Task<RespuestaHttp> DesdeLaSegundaAsync(this EscenarioDeSesion e, HttpMethod metodo, string ruta, string token, object? cuerpo = null) =>
        e.EnviarAsync(metodo, ruta, token, cuerpo, Terminal);
}
