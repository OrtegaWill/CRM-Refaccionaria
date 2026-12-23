using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Posición de la siguiente página de la recuperación: la del último evento entregado.</summary>
public sealed record PosicionDeRecuperacion(int Epoca, long Secuencia);

/// <summary>Respuesta de <c>GET /recuperacion</c>: los sobres de §7.1 y dónde seguir (nulo = no queda nada).</summary>
public sealed record PaginaDeRecuperacion(IReadOnlyList<SobreDeEnlace> Eventos, PosicionDeRecuperacion? Siguiente);

/// <summary>
/// En el central: lo que la sucursal perdió al restaurar un respaldo (SPEC-SYN-002 §8.9 punto 3; IT-643). Entrega los eventos de la sucursal del token
/// posteriores a (época, secuencia) y de épocas menores que la vigente, en orden (época, secuencia), con todo estado (recibido, aplicado, en espera,
/// en revisión o descartado: el hecho ocurrió en la sucursal, D3). Solo lee: no cambia estados ni marcas. Páginas con tope de eventos y de bytes
/// (los mismos del lote que el central acepta); un evento que solo pase el tope de bytes viaja solo.
/// </summary>
public sealed class ServirRecuperacion(IConexionOperacion operacion, IOptions<OpcionesDelEnlace> opciones)
{
    public const string CodigoConsultaNoValida = "syn.recuperacion.consulta_no_valida";

    public static ErrorRegla ConsultaNoValida() =>
        new(CodigoConsultaNoValida, "La recuperación pide 'epoca' menor que la vigente, 'secuencia' de 0 en adelante y 'limite' dentro del tope (SPEC-SYN-002 §8.9).");

    private const string Columnas =
        "id, tipo, version_tipo, organizacion_id, empresa_id, sucursal_id, dispositivo_id, usuario_id, operacion_id, epoca, secuencia, ocurrio_en, CAST(cuerpo AS CHAR)";

    private const string Filtro =
        "sucursal_id = @s AND empresa_id = @e AND organizacion_id = @o AND epoca < @vigente AND (epoca > @ep OR (epoca = @ep AND secuencia > @sec))";

    public async Task<RespuestaDeLineaBase> EjecutarAsync(IdentidadDelEnlace identidad, int? epoca, long? secuencia, int? limite, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(identidad);
        var o = opciones.Value;
        var tope = limite ?? o.EventosPorLote;
        if (epoca is not >= 1 || secuencia is not >= 0 || tope < 1 || tope > o.EventosPorLote)
        {
            return RespuestaDeLineaBase.Sin(422, ConsultaNoValida());
        }

        var pagina = (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var vigentes = await sql.ListarAsync(
                    "SELECT epoca FROM syn_sucursal_enlace WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                    l => l.GetInt32(0), ct, ("@id", identidad.EnlaceId), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId));
                if (vigentes.Count == 0 || epoca >= vigentes[0])
                {
                    return Resultado.Fallo<PaginaDeRecuperacion>(ConsultaNoValida());
                }

                var parametros = new (string, object?)[]
                {
                    ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId), ("@o", identidad.OrganizacionId), ("@vigente", vigentes[0]), ("@ep", epoca), ("@sec", secuencia),
                };

                // Primero los tamaños: la página se corta por bytes sin leer cuerpos que no van a salir. Siempre al menos uno.
                var tamanos = await sql.ListarAsync(
                    $"SELECT epoca, secuencia, LENGTH(cuerpo) FROM syn_bandeja_entrada WHERE {Filtro} ORDER BY epoca, secuencia LIMIT @l",
                    l => (Epoca: l.GetInt32(0), Secuencia: l.GetInt64(1), Bytes: l.GetInt64(2)), ct, [.. parametros, ("@l", tope)]);
                if (tamanos.Count == 0)
                {
                    return Resultado.Correcto(new PaginaDeRecuperacion([], null));
                }

                var cuantos = 1;
                for (var acumulado = tamanos[0].Bytes; cuantos < tamanos.Count && acumulado + tamanos[cuantos].Bytes <= o.BytesPorLote; cuantos++)
                {
                    acumulado += tamanos[cuantos].Bytes;
                }

                var ultimo = tamanos[cuantos - 1];
                // IT-796: con el índice de empresa MySQL puede ordenar (filesort) las filas con el cuerpo y agotar su memoria de ordenación: el orden se
                // resuelve con una consulta angosta de claves y los cuerpos se leen por id, en el orden de las claves.
                var claves = await sql.ListarAsync(
                    $"SELECT id FROM syn_bandeja_entrada WHERE {Filtro} AND (epoca < @hastaEp OR (epoca = @hastaEp AND secuencia <= @hastaSec)) ORDER BY epoca, secuencia",
                    l => l.GetGuid(0), ct, [.. parametros, ("@hastaEp", ultimo.Epoca), ("@hastaSec", ultimo.Secuencia)]);
                var porId = new Dictionary<Guid, SobreDeEnlace>(claves.Count);
                for (var desde = 0; desde < claves.Count; desde += 100)
                {
                    var ids = claves.Skip(desde).Take(100).ToList();
                    var marcas = ids.Select((_, i) => "@i" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
                    foreach (var evento in await sql.ListarAsync(
                        $"SELECT {Columnas} FROM syn_bandeja_entrada WHERE {Filtro} AND id IN ({string.Join(", ", marcas)})",
                        l => new SobreDeEnlace(
                            l.GetGuid(0), l.GetString(1), l.GetInt32(2), l.GetGuid(3), l.GetGuid(4), l.GetGuid(5), l.IsDBNull(6) ? null : l.GetGuid(6),
                            l.IsDBNull(7) ? null : l.GetGuid(7), l.IsDBNull(8) ? null : l.GetGuid(8), l.GetInt32(9), l.GetInt64(10), ComandosSql.Fecha(l, 11),
                            JsonElement.Parse(l.GetString(12))),
                        ct, [.. parametros, .. ids.Select((id, i) => (marcas[i], (object?)id))]))
                    {
                        porId[evento.Id] = evento;
                    }
                }

                var eventos = claves.Where(porId.ContainsKey).Select(id => porId[id]).ToList();

                // Cortada por bytes o página llena: la sucursal pide la siguiente desde el último entregado (una página llena puede ser la última; la
                // siguiente llega vacía y con siguiente nulo, nunca se pierde un evento).
                var cortada = cuantos < tamanos.Count || tamanos.Count == tope;
                return Resultado.Correcto(new PaginaDeRecuperacion(eventos, cortada ? new PosicionDeRecuperacion(ultimo.Epoca, ultimo.Secuencia) : null));
            },
            cancelacion));
        return pagina.EsCorrecto ? RespuestaDeLineaBase.Con(pagina.Valor!) : RespuestaDeLineaBase.Sin(422, pagina.Error!);
    }
}
