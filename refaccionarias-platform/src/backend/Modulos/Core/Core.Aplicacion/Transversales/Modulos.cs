using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

public sealed record ModuloDto(string Codigo, string Nombre, IReadOnlyList<string> Requiere, bool Habilitado, bool Obligatorio);

/// <summary>
/// El paso «módulo habilitado» del canal (arquitectura-core §3, BR-CORE-008). Un módulo instalado está habilitado salvo que la empresa
/// de la sesión lo tenga deshabilitado de forma explícita; los módulos que no están en <c>core_modulo</c> (de pruebas) se dejan pasar.
/// </summary>
public sealed class ModulosHabilitadosPorEmpresa(ComandosSql sql) : IModulosHabilitados
{
    private readonly Dictionary<(Guid, string), bool> _porPeticion = [];

    public async Task<bool> EstaHabilitadoAsync(string codigoModulo, SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (_porPeticion.TryGetValue((sesion.EmpresaId, codigoModulo), out var valor))
        {
            return valor;
        }

        var filas = await sql.ListarAsync(
            "SELECT habilitado FROM core_modulo_habilitado WHERE empresa_id = @e AND modulo = @m", l => l.GetBoolean(0), cancelacion, ("@e", sesion.EmpresaId), ("@m", codigoModulo));
        valor = filas.Count == 0 || filas[0];
        _porPeticion[(sesion.EmpresaId, codigoModulo)] = valor;
        return valor;
    }
}

/// <summary>
/// Habilitar y deshabilitar módulos para la empresa de la sesión (SPEC-CORE-002 §6.4, BR-CORE-008). Habilitar exige las dependencias
/// habilitadas; deshabilitar exige que ningún módulo habilitado lo requiera y que no tenga procesos abiertos. Los datos nunca se borran.
/// CORE y SYN son obligatorios. Las dos operaciones toman primero la fila de la empresa, de modo que dos cambios simultáneos se ejecutan
/// uno tras otro y cada uno ve lo que dejó el anterior.
/// </summary>
public sealed class AdministrarModulos(
    IConexionOperacion operacion, ComandosSql sql, IContextoOperacion contexto, IReloj reloj, IGeneradorIdentificador identificadores, IBitacora bitacora,
    IEnumerable<IProcesosAbiertos> procesos, ILicencias licencias)
{
    private sealed record Fila(Guid Id, string Codigo, string Nombre, IReadOnlyList<string> Requiere, bool Obligatorio, bool Habilitado);

    private async Task<IReadOnlyList<Fila>> CargarAsync(Guid empresaId, CancellationToken ct) =>
        await sql.ListarAsync(
            "SELECT m.id, m.codigo, m.nombre, m.requiere, m.obligatorio, COALESCE(h.habilitado, 1) FROM core_modulo m "
            + "LEFT JOIN core_modulo_habilitado h ON h.modulo = m.codigo AND h.empresa_id = @e ORDER BY m.obligatorio DESC, m.codigo",
            l => new Fila(l.GetGuid(0), l.GetString(1), l.GetString(2), [.. l.GetString(3).Split(',', StringSplitOptions.RemoveEmptyEntries)], l.GetBoolean(4), l.GetBoolean(5)),
            ct,
            ("@e", empresaId));

    private static ModuloDto Dto(Fila f) => new(f.Codigo, f.Nombre, f.Requiere, f.Habilitado, f.Obligatorio);

    public async Task<IReadOnlyList<ModuloDto>> ListarAsync(CancellationToken cancelacion) =>
        [.. (await CargarAsync(contexto.SesionRequerida.EmpresaId, cancelacion)).Select(Dto)];

    public Task<Resultado<ModuloDto>> HabilitarAsync(string codigo, CancellationToken cancelacion) =>
        CambiarAsync(codigo, habilitar: true, cancelacion);

    public Task<Resultado<ModuloDto>> DeshabilitarAsync(string codigo, CancellationToken cancelacion) =>
        CambiarAsync(codigo, habilitar: false, cancelacion);

    private Task<Resultado<ModuloDto>> CambiarAsync(string codigo, bool habilitar, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var sesion = contexto.SesionRequerida;
                _ = await sql.EscalarAsync("SELECT id FROM core_empresa WHERE id = @e FOR UPDATE", ct, ("@e", sesion.EmpresaId));
                var todos = await CargarAsync(sesion.EmpresaId, ct);
                if (todos.FirstOrDefault(m => m.Codigo == codigo) is not { } modulo)
                {
                    return Resultado.Fallo<ModuloDto>(ErroresCore.NoExiste("Módulo"));
                }

                if (modulo.Habilitado == habilitar)
                {
                    return Resultado.Correcto(Dto(modulo));
                }

                if (habilitar)
                {
                    var faltan = modulo.Requiere.Where(r => todos.FirstOrDefault(m => m.Codigo == r) is not { Habilitado: true }).ToList();
                    if (faltan.Count > 0)
                    {
                        return Resultado.Fallo<ModuloDto>(ErroresTransversales.ModuloDependenciaFaltante(faltan));
                    }

                    // IT-685 (SPEC-SYN-004 §7 y §8): solo se habilita lo contratado; sin licencia no se limita. Deshabilitar nunca pregunta.
                    var contratado = await licencias.ModuloContratadoAsync(codigo, new LugarDelAlta(sesion.OrganizacionId, sesion.EmpresaId, sesion.SucursalId), ct);
                    if (!contratado.EsCorrecto)
                    {
                        return Resultado.Fallo<ModuloDto>(contratado.Error!);
                    }
                }
                else
                {
                    if (modulo.Obligatorio)
                    {
                        return Resultado.Fallo<ModuloDto>(ErroresTransversales.ModuloObligatorio(codigo));
                    }

                    var requeridoPor = todos.Where(m => m.Habilitado && m.Requiere.Contains(codigo)).Select(m => m.Codigo).ToList();
                    if (requeridoPor.Count > 0)
                    {
                        return Resultado.Fallo<ModuloDto>(ErroresTransversales.ModuloRequeridoPor(requeridoPor));
                    }

                    var abiertos = new List<DetalleError>();
                    foreach (var consulta in procesos.Where(p => p.Modulo == codigo))
                    {
                        abiertos.AddRange((await consulta.DescribirAsync(sesion.EmpresaId, ct)).Select(d => new DetalleError(codigo, d)));
                    }

                    if (abiertos.Count > 0)
                    {
                        return Resultado.Fallo<ModuloDto>(ErroresTransversales.ModuloProcesosAbiertos(abiertos));
                    }
                }

                var actualizadas = await sql.EjecutarAsync(
                    "UPDATE core_modulo_habilitado SET habilitado = @h, version = version + 1, actualizado_en = @ahora, actualizado_por = @u WHERE empresa_id = @e AND modulo = @m",
                    ct, ("@h", habilitar), ("@ahora", reloj.Ahora), ("@u", sesion.UsuarioId), ("@e", sesion.EmpresaId), ("@m", codigo));
                if (actualizadas == 0)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @m, @h, @ahora, @u, @d, 1)",
                        ct, ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@m", codigo), ("@h", habilitar), ("@ahora", reloj.Ahora), ("@u", sesion.UsuarioId),
                        ("@d", sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId));
                }

                await bitacora.RegistrarAsync(
                    new EntradaDeBitacora(
                        "modulo",
                        modulo.Id,
                        habilitar ? "habilitar" : "deshabilitar",
                        new Dictionary<string, object?> { ["codigo"] = codigo, ["habilitado"] = !habilitar },
                        new Dictionary<string, object?> { ["codigo"] = codigo, ["habilitado"] = habilitar }),
                    ct);
                return Resultado.Correcto(Dto(modulo with { Habilitado = habilitar }));
            },
            cancelacion);
}
