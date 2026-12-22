using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-782 (SPEC-TAL-002 §6; SPEC-TAL-001:434; BR-CORE-001, BR-CORE-002): la entidad <c>tal_hallazgo</c> existe para los archivos de la plataforma. Antes respondía 422. Carga con
/// <c>tal.diagnostico.registrar</c>, lectura con <c>tal.orden.consultar</c>, y un hallazgo de otra sucursal no se ve. Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class ArchivosDeHallazgoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string Entidad = "tal_hallazgo";
    private readonly string _carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it782-").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    private static async Task<Guid> HallazgoAsync(EscenarioDeSesion e, string orden, Guid sucursal, Guid registro)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, registro_id, creado_en) VALUES ("
            + $"UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{orden}'), 1, 'Trabajo ficticio', 'baja', 'recomendacion', 'diagnostico', 'abierto', "
            + $"UUID_TO_BIN('{registro}'), UTC_TIMESTAMP(3))");
        return id;
    }

    private static async Task<RespuestaHttp> SubirAsync(EscenarioDeSesion e, string token, Guid hallazgo)
    {
        using var formulario = new MultipartFormDataContent();
        var archivo = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 5, 7, 3]);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        formulario.Add(archivo, "archivo", "hallazgo.png");
        formulario.Add(new StringContent(Entidad), "entidad");
        formulario.Add(new StringContent(hallazgo.ToString()), "entidadId");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/core/archivos") { Content = formulario };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, respuesta.Content.Headers.ContentType?.MediaType == "application/json" ? JsonElement.Parse(texto) : null, respuesta);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_TAL_002_subir_y_listar_la_fotografia_de_un_hallazgo_con_permiso_y_sin_permiso_403()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: _carpeta);
        var m = await EscenarioTaller.MundoAsync(e);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var (usuario, _) = await e.CrearUsuarioConRolAsync("diagnosticador", ["tal.diagnostico.registrar", "tal.orden.consultar", "tal.orden.consultar_todas"]);
        var hallazgo = await HallazgoAsync(e, orden, EscenarioDeSesion.SucursalId, usuario.Id);
        var token = await e.TokenDeAsync("diagnosticador");

        var sube = await SubirAsync(e, token, hallazgo);
        var lista = await e.ObtenerAsync($"/api/v1/core/archivos?entidad={Entidad}&entidadId={hallazgo}", m.Lector);
        var sinPermiso = await SubirAsync(e, m.Lector, hallazgo);

        Assert.True(sube.Estado is HttpStatusCode.Created or HttpStatusCode.OK, sube.Estado + " " + sube.Texto);
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Estado + " " + lista.Texto);
        Assert.Contains("hallazgo.png", lista.Texto);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_002_un_hallazgo_de_otra_sucursal_no_se_ve_ni_se_le_sube_nada()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: _carpeta);
        var m = await EscenarioTaller.MundoAsync(e);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var (usuario, _) = await e.CrearUsuarioConRolAsync("diagnosticador", ["tal.diagnostico.registrar", "tal.orden.consultar", "tal.orden.consultar_todas"]);
        var ajeno = await HallazgoAsync(e, orden, EscenarioDeSesion.OtraSucursalId, usuario.Id);
        var token = await e.TokenDeAsync("diagnosticador");

        var lista = await e.ObtenerAsync($"/api/v1/core/archivos?entidad={Entidad}&entidadId={ajeno}", m.Lector);
        var sube = await SubirAsync(e, token, ajeno);

        Assert.Equal(HttpStatusCode.NotFound, lista.Estado);
        Assert.Equal(HttpStatusCode.NotFound, sube.Estado);
    }
}
