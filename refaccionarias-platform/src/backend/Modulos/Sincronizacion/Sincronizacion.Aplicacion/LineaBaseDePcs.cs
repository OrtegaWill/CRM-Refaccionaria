using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Línea base de SYN (IT-609 punto 1; SPEC-SYN-002 §8.6): las PCs de la sucursal que ya salieron de <c>pendiente</c>, con su clave pública, en un solo bloque.
/// La sucursal lo exporta por la conexión de la operación (la lectura consistente de <c>TomarLineaBase</c>); el central lo carga con la misma regla del
/// aplicador, por id y <c>version</c>. SYN se registra después de CORE, así la sucursal llega antes que sus PCs. Sin totales para la conciliación: lo que
/// cuadra las PCs es la aplicación por id y versión, y una sucursal ya enlazada no reenvía las suyas (D3).
/// </summary>
public sealed class ExportadorDeLineaBaseDePcs(IConexionOperacion operacion, ISucursales sucursales, IReloj reloj) : IExportadorDeLineaBase
{
    public const int Formato = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Modulo => "syn";

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(
        Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var pcs = await new ComandosSql(operacion).ListarAsync(
            "SELECT id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, version, huella FROM syn_dispositivo "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND estado <> 'pendiente' ORDER BY id",
            l => new PcReplicada(
                l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetString(5), ComandosSql.TextoONulo(l, 6), ComandosSql.FechaONula(l, 7), l.GetInt32(8), HuellaONula(l, 9)),
            cancelacion, ("@e", empresaId), ("@s", sucursalId));
        yield return new BloqueDeLineaBase(Modulo, 1, JsonSerializer.Serialize(new { formato = Formato, pcs }, Json));
    }

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        ArgumentNullException.ThrowIfNull(contexto);
        var raiz = JsonElement.Parse(bloque.Contenido);
        if (raiz.GetProperty("formato").GetInt32() != Formato)
        {
            throw new InvalidOperationException("syn.linea_base.formato_no_soportado");
        }

        var pcs = new List<PcReplicada>();
        foreach (var fila in raiz.GetProperty("pcs").EnumerateArray())
        {
            var pc = PcsEnElCentral.Leer(fila.GetRawText()) ?? throw new InvalidOperationException("syn.linea_base.pc_no_valida");

            // BR-CORE-001: toda PC del bloque es de la empresa y la sucursal autenticadas; si una no lo es, no se escribe nada.
            if (pc.EmpresaId != contexto.EmpresaId || pc.SucursalId != contexto.SucursalId)
            {
                throw new InvalidOperationException("syn.linea_base.pc_de_otra_sucursal");
            }

            pcs.Add(pc);
        }

        var sql = new ComandosSql(operacion);
        foreach (var pc in pcs)
        {
            var guardado = await PcsEnElCentral.GuardarAsync(sql, sucursales, pc, reloj.Ahora, cancelacion);
            if (guardado != GuardadoDePc.Aplicado)
            {
                throw new InvalidOperationException("syn.linea_base.pc_rechazada: " + guardado);
            }
        }
    }

    public Task<TotalesDeModulo> TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion) =>
        Task.FromResult(new TotalesDeModulo(Modulo, new Dictionary<string, decimal>()));

    private static byte[]? HuellaONula(System.Data.Common.DbDataReader lector, int indice) => lector.IsDBNull(indice) ? null : (byte[])lector.GetValue(indice);
}
