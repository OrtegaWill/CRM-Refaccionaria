using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>Crea una sucursal dentro de una empresa que existe (FR-CORE-003, UC-CORE-01).</summary>
public sealed class CrearSucursal(
    IConexionOperacion operacion,
    IRepositorioSucursales sucursales,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<SucursalDto>> EjecutarAsync(
        Guid empresaId, string? codigo, string? nombre, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                if (!await sucursales.ExisteEmpresaAsync(empresaId, ct))
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.NoExiste("Empresa"));
                }

                var creada = Sucursal.Crear(identificadores.Nuevo(), empresaId, codigo, nombre, reloj.Ahora, origen);
                if (!creada.EsCorrecto)
                {
                    return Resultado.Fallo<SucursalDto>(creada.Error!);
                }

                var sucursal = creada.Valor;
                if (await sucursales.ExisteCodigoAsync(empresaId, sucursal.Codigo, ct))
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.CodigoSucursalRepetido());
                }

                try
                {
                    await sucursales.AgregarAsync(sucursal, ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.CodigoSucursalRepetido());
                }

                return Resultado.Correcto(SucursalDto.De(sucursal));
            },
            cancelacion);
}

/// <summary>Edita el nombre de una sucursal con la versión que el cliente leyó (FR-CORE-003).</summary>
public sealed class EditarSucursal(
    IConexionOperacion operacion,
    IRepositorioSucursales sucursales,
    IReloj reloj)
{
    public Task<Resultado<SucursalDto>> EjecutarAsync(
        Guid empresaId, Guid sucursalId, int versionEsperada, string? nombre, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var sucursal = await sucursales.BuscarParaModificarAsync(empresaId, sucursalId, ct);
                if (sucursal is null)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.NoExiste("Sucursal"));
                }

                var editada = sucursal.Editar(versionEsperada, nombre, reloj.Ahora, origen);
                if (!editada.EsCorrecto)
                {
                    return Resultado.Fallo<SucursalDto>(editada.Error!);
                }

                return await GuardarAsync(sucursales, sucursal, ct);
            },
            cancelacion);

    internal static async Task<Resultado<SucursalDto>> GuardarAsync(IRepositorioSucursales sucursales, Sucursal sucursal, CancellationToken cancelacion)
    {
        try
        {
            await sucursales.GuardarAsync(cancelacion);
        }
        catch (ConflictoDeVersionException)
        {
            return Resultado.Fallo<SucursalDto>(ErroresCore.VersionObsoleta("Sucursal"));
        }

        return Resultado.Correcto(SucursalDto.De(sucursal));
    }
}

/// <summary>
/// Suspende una sucursal activa (SPEC-CORE-001 §6, punto 4). Antes pregunta a cada módulo que implemente
/// <see cref="IImpedimentoSuspension"/>: si alguno da motivos, se rechaza con ellos y no cambia nada.
/// El rechazo de operaciones nuevas en una sucursal suspendida lo hace el canal de peticiones (paso 4).
/// </summary>
public sealed class SuspenderSucursal(
    IConexionOperacion operacion,
    IRepositorioSucursales sucursales,
    IEnumerable<IImpedimentoSuspension> impedimentos,
    IReloj reloj)
{
    public Task<Resultado<SucursalDto>> EjecutarAsync(
        Guid empresaId, Guid sucursalId, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var sucursal = await sucursales.BuscarParaModificarAsync(empresaId, sucursalId, ct);
                if (sucursal is null)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.NoExiste("Sucursal"));
                }

                if (sucursal.Estado != EstadoSucursal.Activa)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.TransicionInvalida("suspender", Sucursal.NombreDeEstado(sucursal.Estado)));
                }

                var motivos = new List<string>();
                foreach (var impedimento in impedimentos)
                {
                    motivos.AddRange(await impedimento.MotivosAsync(empresaId, sucursalId, ct));
                }

                if (motivos.Count > 0)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.SuspensionImpedida(motivos));
                }

                var suspendida = sucursal.Suspender(reloj.Ahora, origen);
                return suspendida.EsCorrecto
                    ? await EditarSucursal.GuardarAsync(sucursales, sucursal, ct)
                    : Resultado.Fallo<SucursalDto>(suspendida.Error!);
            },
            cancelacion);
}

/// <summary>Reactiva una sucursal suspendida (SPEC-CORE-001 §5).</summary>
public sealed class ReactivarSucursal(
    IConexionOperacion operacion,
    IRepositorioSucursales sucursales,
    IReloj reloj)
{
    public Task<Resultado<SucursalDto>> EjecutarAsync(
        Guid empresaId, Guid sucursalId, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var sucursal = await sucursales.BuscarParaModificarAsync(empresaId, sucursalId, ct);
                if (sucursal is null)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.NoExiste("Sucursal"));
                }

                var reactivada = sucursal.Reactivar(reloj.Ahora, origen);
                return reactivada.EsCorrecto
                    ? await EditarSucursal.GuardarAsync(sucursales, sucursal, ct)
                    : Resultado.Fallo<SucursalDto>(reactivada.Error!);
            },
            cancelacion);
}
