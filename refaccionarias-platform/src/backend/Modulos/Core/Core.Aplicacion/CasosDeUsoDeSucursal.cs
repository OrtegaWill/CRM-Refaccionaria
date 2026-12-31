using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Crea una sucursal dentro de una empresa de la organización indicada (FR-CORE-003, UC-CORE-01). La empresa se acota a la
/// organización de la sesión: una empresa de otra organización no existe para quien pregunta (IT-004, menor 4).
/// </summary>
public sealed class CrearSucursal(
    IConexionOperacion operacion,
    IRepositorioSucursales sucursales,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    SeriesDeSucursal series,
    ILicencias licencias,
    Adopciones adopciones)
{
    public Task<Resultado<SucursalDto>> EjecutarAsync(
        Guid organizacionId, Guid empresaId, string? codigo, string? nombre, OrigenDelCambio origen, CancellationToken cancelacion, string? zonaHoraria = null) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                if (!await sucursales.ExisteEmpresaAsync(organizacionId, empresaId, ct))
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.NoExiste("Empresa"));
                }

                // IT-727c: sin las series de la adoptada (llegan con la línea base), otra sucursal tomaría prefijos repetidos.
                if (await adopciones.EmpresaPendienteAsync(empresaId, ct))
                {
                    return Resultado.Fallo<SucursalDto>(ErroresDeAdopcion.LineaBasePendiente());
                }

                var creada = Sucursal.Crear(identificadores.Nuevo(), empresaId, codigo, nombre, reloj.Ahora, origen, zonaHoraria);
                if (!creada.EsCorrecto)
                {
                    return Resultado.Fallo<SucursalDto>(creada.Error!);
                }

                var sucursal = creada.Valor;
                if (await sucursales.ExisteCodigoAsync(empresaId, sucursal.Codigo, ct))
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.CodigoSucursalRepetido());
                }

                // IT-685 (SPEC-SYN-004 §8): el tope de sucursales se consulta antes de insertar, en esta transacción.
                var cabe = await licencias.PuedeAgregarAsync(CodigosDeTope.Sucursales, new LugarDelAlta(organizacionId, empresaId, null), repone: false, ct);
                if (!cabe.EsCorrecto)
                {
                    return Resultado.Fallo<SucursalDto>(cabe.Error!);
                }

                try
                {
                    await sucursales.AgregarAsync(sucursal, ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.CodigoSucursalRepetido());
                }

                // DEC-143: una sucursal nueva nace con sus 12 series, en la misma transacción: si algo falla no queda ni sucursal ni series.
                _ = await series.CompletarAsync(sucursal.Id, null, ct);
                return Resultado.Correcto(SucursalDto.De(sucursal, await sucursales.ZonaDeLaEmpresaAsync(empresaId, ct)));
            },
            cancelacion);
}

/// <summary>Edita el nombre de una sucursal con la versión que el cliente leyó (FR-CORE-003).</summary>
public sealed class EditarSucursal(
    IConexionOperacion operacion,
    IRepositorioSucursales sucursales,
    IRepositorioEmpresas empresas,
    IReloj reloj,
    IEnumerable<IOperacionFechadaDeLaEmpresa> operaciones,
    Adopciones adopciones)
{
    // zonaHoraria: zona IANA propia; nula o vacía la quita y la sucursal hereda la de su empresa (IT-476, D2).
    public Task<Resultado<SucursalDto>> EjecutarAsync(
        Guid empresaId, Guid sucursalId, int versionEsperada, string? nombre, OrigenDelCambio origen, CancellationToken cancelacion, string? zonaHoraria = null) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                // Misma exclusión que la zona de la empresa: la fila de la empresa se bloquea antes de leer, y un documento que se
                // guarda al mismo tiempo toma un bloqueo compartido sobre ella (BR-CORE-001; SPEC-REP-001 §6.1).
                await empresas.BloquearAsync(empresaId, ct);
                var sucursal = await sucursales.BuscarParaModificarAsync(empresaId, sucursalId, ct);
                if (sucursal is null)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.NoExiste("Sucursal"));
                }

                // IT-727c (D-3): los datos de la adoptada son los de la sucursal hasta que se acepte su línea base.
                if (await adopciones.LineaBasePendienteAsync(empresaId, sucursalId, ct))
                {
                    return Resultado.Fallo<SucursalDto>(ErroresDeAdopcion.LineaBasePendiente());
                }

                var zonaEmpresa = await sucursales.ZonaDeLaEmpresaAsync(empresaId, ct) ?? string.Empty;
                var efectivaAntes = Sucursal.ZonaEfectiva(sucursal.ZonaHoraria, zonaEmpresa);
                var editada = sucursal.Editar(versionEsperada, nombre, reloj.Ahora, origen, zonaHoraria);
                if (!editada.EsCorrecto)
                {
                    return Resultado.Fallo<SucursalDto>(editada.Error!);
                }

                if (Sucursal.ZonaEfectiva(sucursal.ZonaHoraria, zonaEmpresa) != efectivaAntes)
                {
                    foreach (var modulo in operaciones)
                    {
                        if (await modulo.TieneOperacionFechadaAsync(empresaId, ct))
                        {
                            return Resultado.Fallo<SucursalDto>(ErroresCore.ZonaDeSucursalConOperacion());
                        }
                    }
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

        return Resultado.Correcto(SucursalDto.De(sucursal, await sucursales.ZonaDeLaEmpresaAsync(sucursal.EmpresaId, cancelacion)));
    }
}

/// <summary>
/// Suspende una sucursal activa (SPEC-CORE-001 §6, punto 4). Antes pregunta a cada módulo que implemente
/// <see cref="IImpedimentoSuspension"/>: si alguno da motivos, se rechaza con ellos y no cambia nada.
/// El rechazo de operaciones nuevas en una sucursal suspendida lo hace el canal de peticiones: una sesión de una sucursal que
/// no está activa deja de ser válida.
/// </summary>
public sealed class SuspenderSucursal(
    IConexionOperacion operacion,
    IRepositorioSucursales sucursales,
    IEnumerable<IImpedimentoSuspension> impedimentos,
    IReloj reloj)
{
    public Task<Resultado<SucursalDto>> EjecutarAsync(
        Guid empresaId, Guid sucursalId, Guid sucursalDeLaSesion, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var sucursal = await sucursales.BuscarParaModificarAsync(empresaId, sucursalId, ct);
                if (sucursal is null)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.NoExiste("Sucursal"));
                }

                if (sucursalId == sucursalDeLaSesion)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.SucursalDeLaSesion("suspender"));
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

/// <summary>
/// Da de baja una sucursal (DEC-075): es definitiva, la sucursal queda en solo lectura con toda su historia, no se reactiva, no se
/// edita y no recibe operaciones. Como al suspender, pregunta siempre a cada módulo que implemente <see cref="IImpedimentoSuspension"/>
/// (un turno abierto o una orden en proceso no se pueden dejar en una sucursal que ya no opera), también si la sucursal ya
/// estaba suspendida: pudo recibir trabajo después de suspenderse (DEC-099, punto 9).
/// </summary>
public sealed class DarDeBajaSucursal(
    IConexionOperacion operacion,
    IRepositorioSucursales sucursales,
    IEnumerable<IImpedimentoSuspension> impedimentos,
    IReloj reloj)
{
    public Task<Resultado<SucursalDto>> EjecutarAsync(
        Guid empresaId, Guid sucursalId, Guid sucursalDeLaSesion, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var sucursal = await sucursales.BuscarParaModificarAsync(empresaId, sucursalId, ct);
                if (sucursal is null)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.NoExiste("Sucursal"));
                }

                if (sucursalId == sucursalDeLaSesion)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.SucursalDeLaSesion("dar de baja"));
                }

                if (sucursal.Estado == EstadoSucursal.Baja)
                {
                    return Resultado.Fallo<SucursalDto>(ErroresCore.TransicionInvalida("dar de baja", Sucursal.NombreDeEstado(sucursal.Estado)));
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

                var dada = sucursal.DarDeBaja(reloj.Ahora, origen);
                return dada.EsCorrecto
                    ? await EditarSucursal.GuardarAsync(sucursales, sucursal, ct)
                    : Resultado.Fallo<SucursalDto>(dada.Error!);
            },
            cancelacion);
}

/// <summary>Reactiva una sucursal suspendida (SPEC-CORE-001 §5). Una sucursal de baja no se reactiva (DEC-075).</summary>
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
