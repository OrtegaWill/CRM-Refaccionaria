using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1002, parte A (PS-39; SPEC-TAL-001 §6, líneas 438 y 472; NFR-PRO-04; BR-CORE-001, BR-CORE-002): el acceso directo al archivo de una orden de taller respeta el alcance de la orden en las ocho entidades de archivo de TAL.
/// Una orden de otra sucursal, o donde el mecánico no tiene asignación vigente, responde 404 «core.no_existe» por GET del archivo, por la lista y por la carga, y la carga no deja fila. Los literales del contrato van escritos
/// aquí (L4); los datos son ficticios. Las variantes de sucursal y de asignación van separadas para que un filtro no esconda al otro.
/// </summary>
public sealed class AccesoDirectoAlArchivoDeOrdenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Archivos = "/api/v1/core/archivos";
    private const string Tecnicos = "/api/v1/tal/tecnicos";
    private const string Hallazgo = "tal_hallazgo";

    /// <summary>Las ocho entidades de archivo de TAL con su permiso de lectura y de carga, escritos a mano (L4).</summary>
    private static readonly (string Entidad, string Lectura, string Carga)[] Entidades =
    [
        ("tal_orden_ingreso", "tal.orden.consultar", "tal.orden.abrir"),
        ("tal_orden_firma_ingreso", "tal.orden.consultar_todas", "tal.orden.abrir"),
        ("tal_orden_autorizacion", "tal.orden.consultar_todas", "tal.presupuesto.registrar_autorizacion"),
        ("tal_orden_proceso", "tal.orden.consultar", "tal.actividad.registrar"),
        ("tal_orden_terminado", "tal.orden.consultar", "tal.calidad.liberar"),
        ("tal_orden_firma_entrega", "tal.orden.consultar_todas", "tal.orden.entregar"),
        ("tal_orden_entrega", "tal.orden.consultar", "tal.orden.entregar"),
        (Hallazgo, "tal.orden.consultar", "tal.diagnostico.registrar"),
    ];

    private static readonly string[] TodosLosPermisosDeCarga = [.. Entidades.Select(x => x.Carga).Distinct()];

    private static IEnumerable<(string Entidad, string Lectura, string Carga)> LeiblesPorMecanico => Entidades.Where(x => x.Lectura == "tal.orden.consultar");

    private static string Ruta(string entidad, Guid entidadId) => $"{Archivos}?entidad={entidad}&entidadId={entidadId}";

    private static async Task<(Guid UsuarioId, string Token, string TecnicoId)> TecnicoAsync(MundoDeTaller m, string nombre, params string[] permisos)
    {
        var (usuario, _) = await m.E.CrearUsuarioConRolAsync(nombre, permisos);
        var alta = await m.E.PublicarAsync(Tecnicos, m.Asesor, new { usuarioId = usuario.Id, especialidades = "Frenos" });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        return (usuario.Id, await m.E.TokenDeAsync(nombre), alta.Propiedad("id")!);
    }

    /// <summary>Una orden abierta en la sucursal de la sesión, con el motivo de la falta de firma para poder asignarla.</summary>
    private static async Task<Guid> OrdenAsync(MundoDeTaller m, string identificador)
    {
        var unidad = (await m.OtraUnidadAsync(identificador)).Unidad;
        var abierta = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, unidad));
        var id = abierta.Propiedad("id")!;
        var r = await m.E.PublicarAsync($"{EscenarioTaller.Ruta}/{id}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = 1 });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return Guid.Parse(id);
    }

    /// <summary>Una orden real de la misma empresa pero de la otra sucursal (misma técnica que CancelarOrdenPruebas): ni la sesión ni el mecánico la alcanzan.</summary>
    private static async Task<Guid> OrdenDeOtraSucursalAsync(MundoDeTaller m, string identificador)
    {
        var orden = await OrdenAsync(m, identificador);
        await m.E.EjecutarAsync($"UPDATE tal_orden SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{orden}')");
        Assert.Equal(1, await m.E.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{orden}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));
        return orden;
    }

    private static async Task AsignarAsync(MundoDeTaller m, Guid orden, string tecnico)
    {
        var detalle = await m.E.ObtenerAsync($"{EscenarioTaller.Ruta}/{orden}", m.Asesor);
        Assert.Equal(HttpStatusCode.OK, detalle.Estado);
        var r = await m.E.ConClaveAsync(
            HttpMethod.Post, $"{EscenarioTaller.Ruta}/{orden}/asignaciones", m.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "responsable", tecnicoId = tecnico, version = detalle.Cuerpo.GetProperty("version").GetInt32() }, EscenarioTaller.NuevoId());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }

    private static async Task<Guid> HallazgoAsync(EscenarioDeSesion e, Guid orden, Guid sucursal, Guid registro)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, registro_id, creado_en) VALUES ("
            + $"UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{orden}'), 1, 'Trabajo ficticio', 'baja', 'recomendacion', 'diagnostico', 'abierto', "
            + $"UUID_TO_BIN('{registro}'), UTC_TIMESTAMP(3))");
        return id;
    }

    /// <summary>La entidad que lleva el archivo: la orden, o el hallazgo en la entidad <c>tal_hallazgo</c>.</summary>
    private static Guid Objetivo(string entidad, Guid orden, Guid hallazgo) => entidad == Hallazgo ? hallazgo : orden;

    /// <summary>Un archivo sembrado por cada entidad sobre la orden y el hallazgo dados, subido en la sucursal de la sesión (o en la indicada).</summary>
    private static async Task<Dictionary<string, Guid>> SembrarAsync(EscenarioDeSesion e, string carpeta, Guid orden, Guid hallazgo, Guid? sucursalDelArchivo = null)
    {
        var archivos = new Dictionary<string, Guid>();
        foreach (var (entidad, _, _) in Entidades)
        {
            archivos[entidad] = await EscenarioTaller.ArchivoAsync(e, carpeta, entidad, Objetivo(entidad, orden, hallazgo).ToString(), sucursalDelArchivo);
        }

        return archivos;
    }

    private static async Task<RespuestaHttp> SubirAsync(EscenarioDeSesion e, string token, string entidad, Guid entidadId)
    {
        using var formulario = new MultipartFormDataContent();
        var archivo = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 5, 7, 3]);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        formulario.Add(archivo, "archivo", "orden.png");
        formulario.Add(new StringContent(entidad), "entidad");
        formulario.Add(new StringContent(entidadId.ToString()), "entidadId");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, Archivos) { Content = formulario };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, respuesta.Content.Headers.ContentType?.MediaType == "application/json" ? JsonElement.Parse(texto) : null, respuesta);
    }

    private static void NoExiste(RespuestaHttp r, string contexto) =>
        Assert.True(r.Estado == HttpStatusCode.NotFound && r.Codigo == "core.no_existe", $"{contexto}: esperado 404 core.no_existe; real {(int)r.Estado} {r.Codigo} {r.Texto}");

    /// <summary>200 con el archivo sembrado: el GET trae un PNG y la lista trae el identificador y el nombre del archivo sembrado, no otro.</summary>
    private static async Task VeAsync(EscenarioDeSesion e, string token, string entidad, Guid entidadId, Guid archivo, string contexto)
    {
        var directo = await e.ObtenerAsync($"{Archivos}/{archivo}", token);
        var lista = await e.ObtenerAsync(Ruta(entidad, entidadId), token);
        Assert.True(directo.Estado == HttpStatusCode.OK && directo.Original.Content.Headers.ContentType?.MediaType == "image/png", $"{contexto} GET: esperado 200 image/png; real {(int)directo.Estado} {directo.Original.Content.Headers.ContentType}");
        Assert.True(lista.Estado == HttpStatusCode.OK && lista.Texto.Contains(archivo.ToString(), StringComparison.OrdinalIgnoreCase) && lista.Texto.Contains("sembrado", StringComparison.Ordinal),
            $"{contexto} lista: esperado 200 con {archivo}; real {(int)lista.Estado} {lista.Texto}");
    }

    private static async Task NoVeAsync(EscenarioDeSesion e, string token, string entidad, Guid entidadId, Guid archivo, string contexto)
    {
        NoExiste(await e.ObtenerAsync($"{Archivos}/{archivo}", token), contexto + " GET");
        NoExiste(await e.ObtenerAsync(Ruta(entidad, entidadId), token), contexto + " lista");
    }

    [Fact(Timeout = 300_000)]
    public async Task PS_39_A1_i_el_archivo_de_una_orden_de_otra_sucursal_responde_404_en_las_ocho_entidades()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it1002-").FullName;
        try
        {
            using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: carpeta);
            var m = await EscenarioTaller.MundoAsync(e);
            var (autor, _) = await e.CrearUsuarioConRolAsync("autor", ["tal.orden.consultar"]);
            var ajena = await OrdenDeOtraSucursalAsync(m, "AJENA-1");
            var hallazgoAjeno = await HallazgoAsync(e, ajena, EscenarioDeSesion.OtraSucursalId, autor.Id);
            // El archivo vive en la sucursal de la sesión (BR-CORE-002 no lo esconde por su sucursal): solo el filtro de sucursal de la orden o del hallazgo lo detiene.
            var delArchivoAqui = await SembrarAsync(e, carpeta, ajena, hallazgoAjeno);
            // Y el archivo subido en la otra sucursal, la forma realista de la orden ajena.
            var delArchivoAlla = await SembrarAsync(e, carpeta, ajena, hallazgoAjeno, EscenarioDeSesion.OtraSucursalId);

            foreach (var (entidad, _, _) in Entidades)
            {
                var objetivo = Objetivo(entidad, ajena, hallazgoAjeno);
                await NoVeAsync(e, m.Lector, entidad, objetivo, delArchivoAqui[entidad], $"{entidad} (archivo en la sucursal de la sesión; orden de otra sucursal; con consultar_todas)");
                await NoVeAsync(e, m.Lector, entidad, objetivo, delArchivoAlla[entidad], $"{entidad} (archivo de la otra sucursal)");
            }
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task PS_39_A1_ii_iii_el_mecanico_sin_asignacion_vigente_recibe_404_y_con_ella_200_en_las_entidades_que_lee()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it1002-").FullName;
        try
        {
            using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: carpeta);
            var m = await EscenarioTaller.MundoAsync(e);
            var mecanico = await TecnicoAsync(m, "mecanico-a", "tal.orden.consultar", "tal.actividad.registrar");
            var suya = await OrdenAsync(m, "SUYA-1");
            var otra = await OrdenAsync(m, "OTRA-1");
            var hallazgoSuyo = await HallazgoAsync(e, suya, EscenarioDeSesion.SucursalId, mecanico.UsuarioId);
            var hallazgoOtro = await HallazgoAsync(e, otra, EscenarioDeSesion.SucursalId, mecanico.UsuarioId);
            var deSuya = await SembrarAsync(e, carpeta, suya, hallazgoSuyo);
            var deOtra = await SembrarAsync(e, carpeta, otra, hallazgoOtro);

            foreach (var (entidad, _, _) in LeiblesPorMecanico)
            {
                await NoVeAsync(e, mecanico.Token, entidad, Objetivo(entidad, suya, hallazgoSuyo), deSuya[entidad], $"{entidad} sin asignación, orden suya aún sin asignar");
                await NoVeAsync(e, mecanico.Token, entidad, Objetivo(entidad, otra, hallazgoOtro), deOtra[entidad], $"{entidad} sin asignación, otra orden");
            }

            await AsignarAsync(m, suya, mecanico.TecnicoId);

            foreach (var (entidad, _, _) in LeiblesPorMecanico)
            {
                await VeAsync(e, mecanico.Token, entidad, Objetivo(entidad, suya, hallazgoSuyo), deSuya[entidad], $"{entidad} con asignación vigente");
                await NoVeAsync(e, mecanico.Token, entidad, Objetivo(entidad, otra, hallazgoOtro), deOtra[entidad], $"{entidad} con asignación en otra orden");
            }
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task PS_39_A1_iv_el_jefe_con_consultar_todas_ve_el_archivo_de_su_sucursal_en_las_ocho_entidades()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it1002-").FullName;
        try
        {
            using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: carpeta);
            var m = await EscenarioTaller.MundoAsync(e);
            var (autor, _) = await e.CrearUsuarioConRolAsync("autor", ["tal.orden.consultar"]);
            var orden = await OrdenAsync(m, "JEFE-1");
            var hallazgo = await HallazgoAsync(e, orden, EscenarioDeSesion.SucursalId, autor.Id);
            var archivos = await SembrarAsync(e, carpeta, orden, hallazgo);

            foreach (var (entidad, _, _) in Entidades)
            {
                await VeAsync(e, m.Lector, entidad, Objetivo(entidad, orden, hallazgo), archivos[entidad], $"{entidad} con tal.orden.consultar_todas");
            }
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task PS_39_A2_cargar_un_archivo_en_una_orden_de_otra_sucursal_con_el_permiso_de_carga_responde_404_y_no_deja_fila()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it1002-").FullName;
        try
        {
            using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: carpeta);
            var m = await EscenarioTaller.MundoAsync(e);
            var (autor, _) = await e.CrearUsuarioConRolAsync("autor", ["tal.orden.consultar"]);
            _ = await e.CrearUsuarioConRolAsync("cargador", [.. TodosLosPermisosDeCarga, "tal.orden.consultar", "tal.orden.consultar_todas"]);
            var cargador = await e.TokenDeAsync("cargador");
            var ajena = await OrdenDeOtraSucursalAsync(m, "AJENA-2");
            var hallazgoAjeno = await HallazgoAsync(e, ajena, EscenarioDeSesion.OtraSucursalId, autor.Id);

            foreach (var (entidad, _, _) in Entidades)
            {
                NoExiste(await SubirAsync(e, cargador, entidad, Objetivo(entidad, ajena, hallazgoAjeno)), $"{entidad} carga en orden de otra sucursal");
            }

            Assert.Equal(0, await e.ContarAsync("core_archivo"));
            Assert.Equal(0, await e.ContarAsync("core_archivo_vinculo"));
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task PS_39_A2_cargar_un_archivo_como_mecanico_sin_asignacion_responde_404_sin_fila_y_con_asignacion_201()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it1002-").FullName;
        try
        {
            using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: carpeta);
            var m = await EscenarioTaller.MundoAsync(e);
            var mecanico = await TecnicoAsync(m, "mecanico-b", [.. TodosLosPermisosDeCarga, "tal.orden.consultar"]);
            var orden = await OrdenAsync(m, "SUYA-2");
            var hallazgo = await HallazgoAsync(e, orden, EscenarioDeSesion.SucursalId, mecanico.UsuarioId);

            foreach (var (entidad, _, _) in Entidades)
            {
                NoExiste(await SubirAsync(e, mecanico.Token, entidad, Objetivo(entidad, orden, hallazgo)), $"{entidad} carga sin asignación vigente");
            }

            var sinFila = (await e.ContarAsync("core_archivo"), await e.ContarAsync("core_archivo_vinculo"));

            // Control: con la asignación la misma carga, con el mismo cuerpo, sí se guarda; el 404 de arriba era el alcance y no un cuerpo inválido.
            await AsignarAsync(m, orden, mecanico.TecnicoId);
            foreach (var (entidad, _, _) in Entidades)
            {
                var r = await SubirAsync(e, mecanico.Token, entidad, Objetivo(entidad, orden, hallazgo));
                Assert.True(r.Estado is HttpStatusCode.Created or HttpStatusCode.OK, $"{entidad} carga con asignación: esperado 201; real {(int)r.Estado} {r.Texto}");
            }

            Assert.Equal((0L, 0L), sinFila);
            Assert.Equal(Entidades.Length, await e.ContarAsync("core_archivo"));
            foreach (var (entidad, _, _) in Entidades)
            {
                Assert.Equal(1, await e.ContarAsync("core_archivo_vinculo", $"entidad = '{entidad}' AND entidad_id = UUID_TO_BIN('{Objetivo(entidad, orden, hallazgo)}')"));
            }
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }
}
