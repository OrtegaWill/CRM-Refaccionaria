using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Plataforma.Compartido.Datos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Infraestructura.Repositorios;

internal static class TraduccionDeErrores
{
    /// <summary>Guarda y traduce los rechazos de la base a las excepciones del puerto.</summary>
    public static async Task GuardarAsync(SincronizacionContexto contexto, CancellationToken cancelacion)
    {
        try
        {
            await contexto.SaveChangesAsync(cancelacion);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConflictoDeVersionException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry })
        {
            throw new ConflictoDeUnicidadException(ex);
        }
    }
}

internal sealed class RepositorioDispositivos(SincronizacionContexto contexto) : IRepositorioDispositivos
{
    public async Task AgregarAsync(Dispositivo dispositivo, CancellationToken cancelacion)
    {
        contexto.Dispositivos.Add(dispositivo);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public Task<Dispositivo?> BuscarParaModificarAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion) =>
        contexto.Dispositivos.SingleOrDefaultAsync(d => d.EmpresaId == empresaId && d.SucursalId == sucursalId && d.Id == id, cancelacion);

    public Task<Dispositivo?> BuscarAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion) =>
        contexto.Dispositivos.AsNoTracking().SingleOrDefaultAsync(d => d.EmpresaId == empresaId && d.SucursalId == sucursalId && d.Id == id, cancelacion);

    public Task<Dispositivo?> BuscarPorIdAsync(Guid id, CancellationToken cancelacion) =>
        contexto.Dispositivos.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, cancelacion);

    public async Task<Dispositivo?> BuscarPorIdParaModificarAsync(Guid id, CancellationToken cancelacion) =>
        (await contexto.Dispositivos
            .FromSqlInterpolated($"SELECT * FROM syn_dispositivo WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancelacion)).SingleOrDefault();

    public async Task<Dispositivo?> BuscarPorHuellaAsync(HuellaDeEquipo huella, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(huella);
        var bytes = huella.Bytes;
        return await contexto.Dispositivos.AsNoTracking().SingleOrDefaultAsync(d => EF.Property<byte[]?>(d, "HuellaVigente") == bytes, cancelacion)
            ?? await contexto.Dispositivos.AsNoTracking()
                .Where(d => d.Huella == bytes && d.Estado == EstadoDePc.Revocada)
                .OrderBy(d => d.Id)
                .FirstOrDefaultAsync(cancelacion);
    }

    public Task GuardarAsync(CancellationToken cancelacion) => TraduccionDeErrores.GuardarAsync(contexto, cancelacion);

    public async Task<PaginaDeDatos<Dispositivo>> ListarAsync(
        Guid empresaId, Guid sucursalId, EstadoDePc? estado, string? tipo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var consulta = contexto.Dispositivos.AsNoTracking().Where(d => d.EmpresaId == empresaId && d.SucursalId == sucursalId);
        if (estado is { } e)
        {
            consulta = consulta.Where(d => d.Estado == e);
        }

        if (tipo is not null)
        {
            consulta = consulta.Where(d => d.Tipo == tipo);
        }

        consulta = consulta.OrderBy(d => d.Nombre).ThenBy(d => d.Id);
        return new PaginaDeDatos<Dispositivo>(
            await consulta.Skip(pagina.Saltar).Take(pagina.Tamano).ToListAsync(cancelacion), pagina.Pagina, pagina.Tamano, await consulta.CountAsync(cancelacion));
    }

    public Task<bool> ExisteNombreAsync(Guid sucursalId, string nombre, CancellationToken cancelacion) =>
        contexto.Dispositivos.AsNoTracking().AnyAsync(d => d.SucursalId == sucursalId && d.Nombre == nombre && d.Estado != EstadoDePc.Revocada, cancelacion);

    public async Task<Dispositivo?> BuscarNoRevocadaPorNombreParaModificarAsync(Guid sucursalId, string nombre, CancellationToken cancelacion) =>
        (await contexto.Dispositivos
            .FromSqlInterpolated($"SELECT * FROM syn_dispositivo WHERE sucursal_id = {sucursalId} AND nombre = {nombre} AND estado <> 'revocada' FOR UPDATE")
            .ToListAsync(cancelacion)).SingleOrDefault();

    public Task<bool> HayActivaAsync(Guid sucursalId, CancellationToken cancelacion) =>
        contexto.Dispositivos.AsNoTracking().AnyAsync(d => d.SucursalId == sucursalId && d.Estado == EstadoDePc.Activa, cancelacion);

    public Task<bool> ExisteTipoAsync(string codigo, CancellationToken cancelacion) =>
        contexto.Tipos.AsNoTracking().AnyAsync(t => t.Codigo == codigo, cancelacion);

    public async Task<IReadOnlyList<string>> ModulosDelTipoAsync(string tipo, CancellationToken cancelacion) =>
        await (from m in contexto.ModulosDeTipos.AsNoTracking()
               join t in contexto.Tipos.AsNoTracking() on m.TipoId equals t.Id
               where t.Codigo == tipo
               orderby m.Modulo
               select m.Modulo).ToListAsync(cancelacion);

    public async Task<bool> RegistrarActividadAsync(Guid id, DateTimeOffset ahora, TimeSpan intervalo, CancellationToken cancelacion)
    {
        var ahoraUtc = ahora.UtcDateTime;
        var umbral = (ahora - intervalo).UtcDateTime;
        var filas = await contexto.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE syn_dispositivo SET ultima_actividad_en = {ahoraUtc} WHERE id = {id} AND estado = 'activa' AND (ultima_actividad_en IS NULL OR ultima_actividad_en <= {umbral})",
            cancelacion);
        return filas > 0;
    }
}

internal sealed class RepositorioCodigos(SincronizacionContexto contexto) : IRepositorioCodigos
{
    public async Task AgregarAsync(CodigoActivacion codigo, CancellationToken cancelacion)
    {
        contexto.Codigos.Add(codigo);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public Task<bool> ExisteResumenAsync(byte[] resumen, CancellationToken cancelacion) =>
        contexto.Codigos.AsNoTracking().AnyAsync(c => c.Resumen == resumen, cancelacion);

    public async Task<CodigoActivacion?> BuscarPorResumenParaModificarAsync(byte[] resumen, CancellationToken cancelacion) =>
        (await contexto.Codigos
            .FromSqlInterpolated($"SELECT * FROM syn_codigo_activacion WHERE resumen = {resumen} FOR UPDATE")
            .ToListAsync(cancelacion)).SingleOrDefault();

    public async Task<IReadOnlyList<CodigoActivacion>> ListarVigentesDeParaModificarAsync(Guid pcId, DateTimeOffset ahora, CancellationToken cancelacion) =>
        await contexto.Codigos
            .FromSqlInterpolated(
                $"SELECT * FROM syn_codigo_activacion WHERE pc_id = {pcId} AND usado_en IS NULL AND vence_en > {ahora.UtcDateTime} ORDER BY id FOR UPDATE")
            .ToListAsync(cancelacion);

    public async Task<int> AnularVigentesAsync(Guid pcId, DateTimeOffset ahora, OrigenDelCambio origen, CancellationToken cancelacion)
    {
        var vigentes = await ListarVigentesDeParaModificarAsync(pcId, ahora, cancelacion);
        if (vigentes.Count == 0)
        {
            return 0;
        }

        foreach (var codigo in vigentes)
        {
            codigo.Anular(ahora, origen);
        }

        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
        return vigentes.Count;
    }

    public async Task<IReadOnlyDictionary<Guid, DateTimeOffset>> VencimientosVigentesAsync(
        IReadOnlyCollection<Guid> pcIds, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        if (pcIds.Count == 0)
        {
            return new Dictionary<Guid, DateTimeOffset>();
        }

        var filas = await contexto.Codigos.AsNoTracking()
            .Where(c => pcIds.Contains(c.PcId) && c.UsadoEn == null && c.VenceEn > ahora)
            .Select(c => new { c.PcId, c.VenceEn })
            .ToListAsync(cancelacion);
        return filas.GroupBy(f => f.PcId).ToDictionary(g => g.Key, g => g.Max(f => f.VenceEn));
    }

    public Task GuardarAsync(CancellationToken cancelacion) => TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
}

internal sealed class RepositorioDesafios(SincronizacionContexto contexto) : IRepositorioDesafios
{
    public async Task AgregarAsync(Desafio desafio, int maximoVivos, CancellationToken cancelacion)
    {
        contexto.Desafios.Add(desafio);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);

        // La tabla no crece sin tope: se borran los desafíos vencidos hace más de un día y, por PC, los sin consumir que pasan del tope.
        var haceUnDia = (desafio.CreadoEn - TimeSpan.FromDays(1)).UtcDateTime;
        _ = await contexto.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM syn_desafio WHERE vence_en < {haceUnDia}", cancelacion);
        var pc = desafio.PcId;
        _ = await contexto.Database.ExecuteSqlInterpolatedAsync(
            $@"DELETE FROM syn_desafio WHERE pc_id = {pc} AND consumido_en IS NULL AND id NOT IN (
                 SELECT id FROM (SELECT id FROM syn_desafio WHERE pc_id = {pc} AND consumido_en IS NULL ORDER BY creado_en DESC, id DESC LIMIT {maximoVivos}) AS vivos)",
            cancelacion);
    }

    public async Task<bool> ConsumirAsync(Guid pcId, byte[] resumen, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var ahoraUtc = ahora.UtcDateTime;
        var filas = await contexto.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE syn_desafio SET consumido_en = {ahoraUtc} WHERE pc_id = {pcId} AND resumen = {resumen} AND consumido_en IS NULL AND vence_en > {ahoraUtc}",
            cancelacion);
        return filas == 1;
    }

    public async Task DarPorContestadoAsync(Guid pcId, byte[] resumen, CancellationToken cancelacion) =>
        _ = await contexto.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE syn_desafio SET origen = NULL WHERE pc_id = {pcId} AND resumen = {resumen}", cancelacion);

    public async Task<DateTimeOffset?> UltimoSinContestarAsync(string origen, CancellationToken cancelacion) =>
        await contexto.Desafios.AsNoTracking().Where(d => d.Origen == origen).OrderByDescending(d => d.CreadoEn)
            .Select(d => (DateTimeOffset?)d.CreadoEn).FirstOrDefaultAsync(cancelacion);

    public Task<int> ContarSinContestarAsync(string origen, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancelacion) =>
        contexto.Desafios.AsNoTracking().CountAsync(d => d.Origen == origen && d.CreadoEn >= desde && d.CreadoEn <= hasta, cancelacion);
}

internal sealed class CandadoPorClave(IConexionOperacion operacion) : ICandadoPorClave
{
    private const int SegundosDeEsperaDelCandado = 10;

    // El nombre es de toda la instancia de MySQL: incluye la base. SHA2 de 256 bits cabe en los 64 caracteres que admite.
    private const string Nombre = "SHA2(CONCAT_WS(':', @ambito, DATABASE(), @clave), 256)";

    public async Task<T> EnExclusivaAsync<T>(string ambito, string clave, Func<CancellationToken, Task<T>> trabajo, T siOcupado, CancellationToken cancelacion)
    {
        if (operacion.Transaccion is not null)
        {
            throw new InvalidOperationException("El candado se toma antes de la transacción: soltarlo antes de confirmar no serializa.");
        }

        if (operacion.Conexion.State != ConnectionState.Open)
        {
            await operacion.Conexion.OpenAsync(cancelacion);
        }

        if (await CandadoAsync($"SELECT GET_LOCK({Nombre}, {SegundosDeEsperaDelCandado})", ambito, clave, cancelacion) != 1)
        {
            return siOcupado;
        }

        try
        {
            return await trabajo(cancelacion);
        }
        finally
        {
            // Si la conexión murió, MySQL ya soltó el candado.
            if (operacion.Conexion.State == ConnectionState.Open)
            {
                _ = await CandadoAsync($"SELECT RELEASE_LOCK({Nombre})", ambito, clave, CancellationToken.None);
            }
        }
    }

    private async Task<long> CandadoAsync(string sentencia, string ambito, string clave, CancellationToken cancelacion)
    {
        await using var comando = operacion.Conexion.CreateCommand();
        comando.CommandText = sentencia;
        foreach (var (nombre, valor) in new[] { ("@ambito", ambito), ("@clave", clave) })
        {
            var parametro = comando.CreateParameter();
            parametro.ParameterName = nombre;
            parametro.Value = valor;
            _ = comando.Parameters.Add(parametro);
        }

        return await comando.ExecuteScalarAsync(cancelacion) is { } resultado and not DBNull ? Convert.ToInt64(resultado, CultureInfo.InvariantCulture) : 0;
    }
}

internal sealed class RepositorioIntentosDeActivacion(SincronizacionContexto contexto) : IRepositorioIntentosDeActivacion
{
    public async Task AgregarAsync(IntentoDeActivacion intento, CancellationToken cancelacion)
    {
        contexto.Intentos.Add(intento);
        await TraduccionDeErrores.GuardarAsync(contexto, cancelacion);
    }

    public async Task<DateTimeOffset?> UltimoAsync(string origen, CancellationToken cancelacion) =>
        await contexto.Intentos.AsNoTracking().Where(i => i.Origen == origen).OrderByDescending(i => i.OcurridoEn)
            .Select(i => (DateTimeOffset?)i.OcurridoEn).FirstOrDefaultAsync(cancelacion);

    public Task<int> ContarAsync(string origen, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancelacion) =>
        contexto.Intentos.AsNoTracking().CountAsync(i => i.Origen == origen && i.OcurridoEn >= desde && i.OcurridoEn <= hasta, cancelacion);

    public async Task<DateTimeOffset?> UltimoDeCodigoAsync(byte[] resumen, CancellationToken cancelacion) =>
        await contexto.Intentos.AsNoTracking().Where(i => i.ResumenCodigo == resumen).OrderByDescending(i => i.OcurridoEn)
            .Select(i => (DateTimeOffset?)i.OcurridoEn).FirstOrDefaultAsync(cancelacion);

    public Task<int> ContarDeCodigoAsync(byte[] resumen, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancelacion) =>
        contexto.Intentos.AsNoTracking().CountAsync(i => i.ResumenCodigo == resumen && i.OcurridoEn >= desde && i.OcurridoEn <= hasta, cancelacion);

    public async Task PurgarAsync(DateTimeOffset anterioresA, CancellationToken cancelacion)
    {
        var limite = anterioresA.UtcDateTime;
        _ = await contexto.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM syn_intento_activacion WHERE ocurrido_en < {limite}", cancelacion);
    }
}
