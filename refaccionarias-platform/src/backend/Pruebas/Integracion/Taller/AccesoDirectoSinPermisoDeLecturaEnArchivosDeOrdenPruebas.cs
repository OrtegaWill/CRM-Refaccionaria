using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1061 (PS-39, mitad 403 de la decisión D-1 / DEC-331; SPEC-TAL-001 §6; BR-CORE-003): quien no tiene el permiso de lectura de la entidad de archivos recibe 403 «core.permiso.denegado» exacto, por GET del archivo y por la lista,
/// sobre un recurso REAL de su sucursal, y la petición no cambia nada (conteo y CHECKSUM TABLE de todas las tablas salvo core_idempotencia, que es de las peticiones con clave y los GET no la usan).
/// El 404 de la orden ajena o no asignada lo prueba AccesoDirectoAlArchivoDeOrdenPruebas (IT-1002); aquí el permiso falta y la orden sí es alcanzable. Los literales del contrato van escritos aquí (L4); los datos son ficticios.
/// Control propio de cada caso: quien sí tiene el permiso lee el mismo archivo con 200, así el 403 lo explica solo el permiso.
/// </summary>
public sealed class AccesoDirectoSinPermisoDeLecturaEnArchivosDeOrdenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Archivos = "/api/v1/core/archivos";
    private const string Tecnicos = "/api/v1/tal/tecnicos";
    private const string Hallazgo = "tal_hallazgo";
    private const string Denegado = "core.permiso.denegado";

    /// <summary>Las ocho entidades de archivo de TAL con su permiso de lectura, escrito a mano (L4). Las tres primeras exigen consultar_todas: el mecánico no lo tiene.</summary>
    private static readonly (string Entidad, string Lectura)[] Entidades =
    [
        ("tal_orden_firma_ingreso", "tal.orden.consultar_todas"),
        ("tal_orden_autorizacion", "tal.orden.consultar_todas"),
        ("tal_orden_firma_entrega", "tal.orden.consultar_todas"),
        ("tal_orden_ingreso", "tal.orden.consultar"),
        ("tal_orden_proceso", "tal.orden.consultar"),
        ("tal_orden_terminado", "tal.orden.consultar"),
        ("tal_orden_entrega", "tal.orden.consultar"),
        (Hallazgo, "tal.orden.consultar"),
    ];

    private static IEnumerable<string> DeConsultarTodas => Entidades.Where(x => x.Lectura == "tal.orden.consultar_todas").Select(x => x.Entidad);

    private static string Ruta(string entidad, Guid entidadId) => $"{Archivos}?entidad={entidad}&entidadId={entidadId}";

    private static Guid Objetivo(string entidad, Guid orden, Guid hallazgo) => entidad == Hallazgo ? hallazgo : orden;

    private static async Task<(Guid UsuarioId, string Token, string TecnicoId)> TecnicoAsync(MundoDeTaller m, string nombre, params string[] permisos)
    {
        var (usuario, _) = await m.E.CrearUsuarioConRolAsync(nombre, permisos);
        var alta = await m.E.PublicarAsync(Tecnicos, m.Asesor, new { usuarioId = usuario.Id, especialidades = "Frenos" });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        return (usuario.Id, await m.E.TokenDeAsync(nombre), alta.Propiedad("id")!);
    }

    private static async Task<Guid> OrdenAsync(MundoDeTaller m, string identificador)
    {
        var unidad = (await m.OtraUnidadAsync(identificador)).Unidad;
        var abierta = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, unidad));
        var id = abierta.Propiedad("id")!;
        var r = await m.E.PublicarAsync($"{EscenarioTaller.Ruta}/{id}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = 1 });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return Guid.Parse(id);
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

    private static async Task<Guid> HallazgoAsync(EscenarioDeSesion e, Guid orden, Guid registro)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, registro_id, creado_en) VALUES ("
            + $"UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UUID_TO_BIN('{orden}'), 1, 'Trabajo ficticio', 'baja', 'recomendacion', 'diagnostico', 'abierto', "
            + $"UUID_TO_BIN('{registro}'), UTC_TIMESTAMP(3))");
        return id;
    }

    private static async Task<Dictionary<string, Guid>> SembrarAsync(EscenarioDeSesion e, string carpeta, Guid orden, Guid hallazgo)
    {
        var archivos = new Dictionary<string, Guid>();
        foreach (var (entidad, _) in Entidades)
        {
            archivos[entidad] = await EscenarioTaller.ArchivoAsync(e, carpeta, entidad, Objetivo(entidad, orden, hallazgo).ToString());
        }

        return archivos;
    }

    /// <summary>Conteo y suma de comprobación de cada tabla base, salvo core_idempotencia (solo la escriben las peticiones con clave).</summary>
    private static async Task<Dictionary<string, long>> FotoAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new Dictionary<string, long>();
        foreach (var tabla in tablas)
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    private static void Denegada(RespuestaHttp r, string contexto) =>
        Assert.True(r.Estado == HttpStatusCode.Forbidden && r.Codigo == Denegado, $"{contexto}: esperado 403 {Denegado}; real {(int)r.Estado} {r.Codigo} {r.Texto}");

    private static async Task NoLeeAsync(EscenarioDeSesion e, string token, string entidad, Guid entidadId, Guid archivo, string contexto)
    {
        Denegada(await e.ObtenerAsync($"{Archivos}/{archivo}", token), contexto + " GET");
        Denegada(await e.ObtenerAsync(Ruta(entidad, entidadId), token), contexto + " lista");
    }

    private static async Task LeeAsync(EscenarioDeSesion e, string token, string entidad, Guid entidadId, Guid archivo, string contexto)
    {
        var directo = await e.ObtenerAsync($"{Archivos}/{archivo}", token);
        var lista = await e.ObtenerAsync(Ruta(entidad, entidadId), token);
        Assert.True(directo.Estado == HttpStatusCode.OK && directo.Original.Content.Headers.ContentType?.MediaType == "image/png", $"{contexto} GET: esperado 200 image/png; real {(int)directo.Estado} {directo.Original.Content.Headers.ContentType}");
        Assert.True(lista.Estado == HttpStatusCode.OK && lista.Texto.Contains(archivo.ToString(), StringComparison.OrdinalIgnoreCase) && lista.Texto.Contains("sembrado", StringComparison.Ordinal),
            $"{contexto} lista: esperado 200 con {archivo}; real {(int)lista.Estado} {lista.Texto}");
    }

    [Fact(Timeout = 300_000)]
    public async Task PS_39_403_el_mecanico_sin_consultar_todas_recibe_403_en_firma_ingreso_autorizacion_y_firma_entrega_con_y_sin_asignacion()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it1061-").FullName;
        try
        {
            using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: carpeta);
            var m = await EscenarioTaller.MundoAsync(e);
            var mecanico = await TecnicoAsync(m, "mecanico-c", "tal.orden.consultar", "tal.actividad.registrar");
            var orden = await OrdenAsync(m, "SUYA-403");
            var hallazgo = await HallazgoAsync(e, orden, mecanico.UsuarioId);
            var archivos = await SembrarAsync(e, carpeta, orden, hallazgo);
            var antes = await FotoAsync(e);

            // Variante 1: sin asignación vigente (la orden es de su sucursal, pero el permiso falta: 403 y no 404).
            foreach (var entidad in DeConsultarTodas)
            {
                await NoLeeAsync(e, mecanico.Token, entidad, orden, archivos[entidad], $"{entidad} mecánico sin consultar_todas, sin asignación");
            }

            // Variante 2: con asignación vigente (el alcance de la orden sí lo cubre; solo falta el permiso).
            await AsignarAsync(m, orden, mecanico.TecnicoId);
            var trasAsignar = await FotoAsync(e);
            foreach (var entidad in DeConsultarTodas)
            {
                await NoLeeAsync(e, mecanico.Token, entidad, orden, archivos[entidad], $"{entidad} mecánico sin consultar_todas, con asignación");
            }

            Assert.Equal(trasAsignar, await FotoAsync(e));
            Assert.True(antes.Keys.All(k => !k.StartsWith("core_archivo", StringComparison.Ordinal) || antes[k] == trasAsignar[k]), "core_archivo y su vínculo no cambian al asignar ni al leer");

            // Controles propios: el mismo mecánico, misma orden, misma asignación lee con 200 las entidades de consultar; el jefe con consultar_todas lee las tres con 200.
            foreach (var (entidad, _) in Entidades.Where(x => x.Lectura == "tal.orden.consultar"))
            {
                await LeeAsync(e, mecanico.Token, entidad, Objetivo(entidad, orden, hallazgo), archivos[entidad], $"{entidad} control del mecánico con asignación");
            }

            foreach (var entidad in DeConsultarTodas)
            {
                await LeeAsync(e, m.Lector, entidad, orden, archivos[entidad], $"{entidad} control del jefe con consultar_todas");
            }
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task PS_39_403_quien_no_tiene_ningun_permiso_de_lectura_recibe_403_en_las_ocho_entidades()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it1061-").FullName;
        try
        {
            using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: carpeta);
            var m = await EscenarioTaller.MundoAsync(e);
            var (autor, _) = await e.CrearUsuarioConRolAsync("autor", ["tal.orden.consultar"]);
            _ = await e.CrearUsuarioConRolAsync("solo-carga", ["tal.orden.abrir", "tal.diagnostico.registrar"]);
            var soloCarga = await e.TokenDeAsync("solo-carga");
            var orden = await OrdenAsync(m, "SUYA-403B");
            var hallazgo = await HallazgoAsync(e, orden, autor.Id);
            var archivos = await SembrarAsync(e, carpeta, orden, hallazgo);
            var antes = await FotoAsync(e);

            foreach (var (entidad, _) in Entidades)
            {
                await NoLeeAsync(e, soloCarga, entidad, Objetivo(entidad, orden, hallazgo), archivos[entidad], $"{entidad} usuario con permiso de carga y sin permiso de lectura");
            }

            Assert.Equal(antes, await FotoAsync(e));

            foreach (var (entidad, _) in Entidades)
            {
                await LeeAsync(e, m.Lector, entidad, Objetivo(entidad, orden, hallazgo), archivos[entidad], $"{entidad} control del jefe con consultar_todas");
            }
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }
}
