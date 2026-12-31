using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>Datos de una empresa tal como los captura quien administra (FR-CORE-002).</summary>
public sealed record DatosDeEmpresa(
    string? RazonSocial,
    string? IdentificadorFiscal,
    string? Moneda,
    string? ZonaHoraria,
    bool PreciosConImpuesto);

/// <summary>Crea una empresa dentro de una organización que existe (FR-CORE-002, UC-CORE-01).</summary>
public sealed class CrearEmpresa(
    IConexionOperacion operacion,
    IRepositorioOrganizaciones organizaciones,
    IRepositorioEmpresas empresas,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<EmpresaDto>> EjecutarAsync(
        Guid organizacionId, DatosDeEmpresa datos, OrigenDelCambio origen, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (await organizaciones.BuscarAsync(organizacionId, ct) is null)
                {
                    return Resultado.Fallo<EmpresaDto>(ErroresCore.NoExiste("Organización"));
                }

                var creada = Empresa.Crear(
                    identificadores.Nuevo(),
                    organizacionId,
                    datos.RazonSocial,
                    datos.IdentificadorFiscal,
                    datos.Moneda,
                    datos.ZonaHoraria,
                    datos.PreciosConImpuesto,
                    reloj.Ahora,
                    origen);
                if (!creada.EsCorrecto)
                {
                    return Resultado.Fallo<EmpresaDto>(creada.Error!);
                }

                var empresa = creada.Valor;
                if (await empresas.ExisteIdentificadorFiscalAsync(organizacionId, empresa.IdentificadorFiscal, null, ct))
                {
                    return Resultado.Fallo<EmpresaDto>(ErroresCore.IdentificadorFiscalRepetido());
                }

                try
                {
                    await empresas.AgregarAsync(empresa, ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<EmpresaDto>(ErroresCore.IdentificadorFiscalRepetido());
                }

                // IT-482: la primera empresa registrada de la organización es su dueña.
                await organizaciones.AsignarDuenaSiFaltaAsync(organizacionId, empresa.Id, reloj.Ahora, origen, ct);
                return Resultado.Correcto(EmpresaDto.De(empresa));
            },
            cancelacion);
    }
}

/// <summary>Edita los datos de una empresa con la versión que el cliente leyó (FR-CORE-002).</summary>
public sealed class EditarEmpresa(
    IConexionOperacion operacion,
    IRepositorioEmpresas empresas,
    IReloj reloj,
    IEnumerable<IOperacionFechadaDeLaEmpresa> operaciones,
    Adopciones adopciones)
{
    public Task<Resultado<EmpresaDto>> EjecutarAsync(
        Guid organizacionId, Guid empresaId, int versionEsperada, DatosDeEmpresa datos, OrigenDelCambio origen, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                // Bloquea la fila antes de leerla y de mirar la operación: un documento que se guarda al mismo tiempo toma un bloqueo compartido sobre ella (llave foránea).
                await empresas.BloquearAsync(empresaId, ct);
                var empresa = await empresas.BuscarParaModificarAsync(organizacionId, empresaId, ct);
                if (empresa is null)
                {
                    return Resultado.Fallo<EmpresaDto>(ErroresCore.NoExiste("Empresa"));
                }

                // IT-727c (D-3): los datos de la adoptada son los de la sucursal hasta que se acepte su línea base.
                if (await adopciones.EmpresaPendienteAsync(empresaId, ct))
                {
                    return Resultado.Fallo<EmpresaDto>(ErroresDeAdopcion.LineaBasePendiente());
                }

                var zonaAnterior = empresa.ZonaHoraria;
                var editada = empresa.Editar(
                    versionEsperada, datos.RazonSocial, datos.IdentificadorFiscal, datos.Moneda, datos.ZonaHoraria, datos.PreciosConImpuesto, reloj.Ahora, origen);
                if (!editada.EsCorrecto)
                {
                    return Resultado.Fallo<EmpresaDto>(editada.Error!);
                }

                if (empresa.ZonaHoraria != zonaAnterior)
                {
                    foreach (var modulo in operaciones)
                    {
                        if (await modulo.TieneOperacionFechadaAsync(empresaId, ct))
                        {
                            return Resultado.Fallo<EmpresaDto>(ErroresCore.ZonaConOperacion());
                        }
                    }
                }

                if (await empresas.ExisteIdentificadorFiscalAsync(organizacionId, empresa.IdentificadorFiscal, empresa.Id, ct))
                {
                    return Resultado.Fallo<EmpresaDto>(ErroresCore.IdentificadorFiscalRepetido());
                }

                try
                {
                    await empresas.GuardarAsync(ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<EmpresaDto>(ErroresCore.IdentificadorFiscalRepetido());
                }
                catch (ConflictoDeVersionException)
                {
                    return Resultado.Fallo<EmpresaDto>(ErroresCore.VersionObsoleta("Empresa"));
                }

                return Resultado.Correcto(EmpresaDto.De(empresa));
            },
            cancelacion);
    }
}
