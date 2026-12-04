using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Las series de folios para la verificación de los demás módulos.</summary>
public sealed class ConsultaDeSeriesParaVerificacion(ComandosSql sql) : ISeriesParaVerificacion
{
    public Task<IReadOnlyList<SerieParaVerificacion>> ListarAsync(CancellationToken cancelacion) =>
        sql.ListarAsync(
            "SELECT sucursal_id, tipo_documento, prefijo, siguiente FROM core_serie_folio",
            l => new SerieParaVerificacion(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetInt64(3)),
            cancelacion);
}

/// <summary>Comprobaciones de los datos de CORE: referencias huérfanas y series de folios en un estado posible (BR-CORE-006).</summary>
public sealed class VerificacionDeDatosDeCore(IConexionOperacion operacion, ComandosSql sql) : IVerificacionDeDatos
{
    private static readonly RelacionInterna[] Relaciones =
    [
        new("core_empresa", "organizacion_id", "core_organizacion"),
        new("core_sucursal", "empresa_id", "core_empresa"),
        new("core_usuario", "organizacion_id", "core_organizacion"),
        new("core_sesion", "usuario_id", "core_usuario"),
        new("core_rol", "empresa_id", "core_empresa"),
        new("core_asignacion_rol", "usuario_id", "core_usuario"),
        new("core_asignacion_rol", "rol_id", "core_rol"),
        new("core_serie_folio", "empresa_id", "core_empresa"),
        new("core_serie_folio", "sucursal_id", "core_sucursal"),
    ];

    public string Modulo => "core";

    public async Task<IReadOnlyList<ComprobacionDeDatos>> ComprobarAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var resultados = new List<ComprobacionDeDatos>(await ReferenciasHuerfanas.ComprobarAsync(sql, Modulo, Relaciones, ct));

                // Un folio emitido adelanta el siguiente: una serie con menos números disponibles hacia atrás que folios emitidos retrocedió.
                const string Retrocedidas = " FROM core_serie_folio WHERE siguiente <= folios_emitidos";
                var series = await sql.ContarAsync("SELECT COUNT(*) FROM core_serie_folio", ct);
                var fallas = await sql.ContarAsync("SELECT COUNT(*)" + Retrocedidas, ct);
                var muestras = await sql.ListarAsync("SELECT id" + Retrocedidas + " LIMIT " + ReferenciasHuerfanas.Muestras, l => l.GetGuid(0).ToString(), ct);
                resultados.Add(new ComprobacionDeDatos("core.folios.series", series, fallas, muestras));
                return Resultado.Correcto<IReadOnlyList<ComprobacionDeDatos>>(resultados);
            },
            cancelacion)).Valor;
}
