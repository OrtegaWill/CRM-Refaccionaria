using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Base de las entidades de archivo de la orden (SPEC-TAL-001 §6.1 punto 6): la orden debe existir y ser de la empresa <em>y de la sucursal</em> de la sesión, así que una fotografía de una orden
/// ajena responde 404 aunque se conozca su identificador (NFR-PRO-04). <c>ExisteAsync</c> recibe solo la empresa: la sucursal sale del contexto. El mecánico solo alcanza las fotografías de las órdenes donde tiene asignación vigente
/// (<see cref="AlcanceDelTecnico"/>, OC-08). TAL decide el alcance: <c>tal_orden</c> es de sucursal, así que el archivo solo se ve donde se subió.
/// </summary>
public abstract class ArchivosDeOrden(ComandosSql sql, IContextoOperacion contexto, AlcanceDelTecnico alcance) : IEntidadConArchivos
{
    public abstract string Entidad { get; }

    public AlcanceDeArchivos Alcance => AlcanceDeArchivos.Sucursal;

    public abstract string PermisoDeCarga { get; }

    public abstract string PermisoDeLectura { get; }

    public async Task<bool> ExisteAsync(Guid empresaId, Guid entidadId, CancellationToken cancelacion)
    {
        var sesion = contexto.Sesion;
        if (sesion is null)
        {
            return false;
        }

        return (await sql.ListarAsync(
            "SELECT 1 FROM tal_orden WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", l => l.GetInt32(0), cancelacion, ("@i", entidadId), ("@e", empresaId), ("@s", sesion.SucursalId))).Count == 1
            && empresaId == sesion.EmpresaId && await alcance.PuedeAsync(entidadId, cancelacion);
    }
}

/// <summary>Fotografías de la recepción: <c>tal_orden_ingreso</c>.</summary>
public sealed class ArchivosDeIngreso(ComandosSql sql, IContextoOperacion contexto, AlcanceDelTecnico alcance) : ArchivosDeOrden(sql, contexto, alcance)
{
    public const string NombreDeEntidad = "tal_orden_ingreso";

    public override string Entidad => NombreDeEntidad;

    public override string PermisoDeCarga => PermisosDeTaller.OrdenAbrir;

    public override string PermisoDeLectura => PermisosDeTaller.OrdenConsultar;
}

/// <summary>La firma de ingreso, en pantalla o en papel digitalizado: <c>tal_orden_firma_ingreso</c>. Se ve solo con <c>tal.orden.consultar_todas</c>.</summary>
public sealed class ArchivosDeFirmaDeIngreso(ComandosSql sql, IContextoOperacion contexto, AlcanceDelTecnico alcance) : ArchivosDeOrden(sql, contexto, alcance)
{
    public const string NombreDeEntidad = "tal_orden_firma_ingreso";

    public override string Entidad => NombreDeEntidad;

    public override string PermisoDeCarga => PermisosDeTaller.OrdenAbrir;

    public override string PermisoDeLectura => PermisosDeTaller.OrdenConsultarTodas;
}

/// <summary>
/// <see cref="IProcesosAbiertos"/> e <see cref="IImpedimentoSuspension"/> de TAL (SPEC-TAL-001 §6.1 punto 1; BR-CORE-008): con órdenes abiertas (no entregadas ni canceladas) TAL no se deshabilita
/// y su sucursal no se suspende. Deshabilitar es de la empresa (todas sus sucursales); suspender, de una sucursal. Solo lectura.
/// </summary>
public sealed class ProcesosDeTallerAbiertos(ComandosSql sql) : IProcesosAbiertos, IImpedimentoSuspension
{
    private const string Abiertas = "estado NOT IN ('entregada', 'cancelada')";

    public string Modulo => DeclaracionTaller.Codigo;

    public async Task<IReadOnlyList<string>> DescribirAsync(Guid empresaId, CancellationToken cancelacion)
    {
        var n = await sql.ContarAsync($"SELECT COUNT(*) FROM tal_orden WHERE empresa_id = @e AND {Abiertas}", cancelacion, ("@e", empresaId));
        return n > 0 ? [Texto(n)] : [];
    }

    public async Task<IReadOnlyList<string>> MotivosAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var n = await sql.ContarAsync($"SELECT COUNT(*) FROM tal_orden WHERE empresa_id = @e AND sucursal_id = @s AND {Abiertas}", cancelacion, ("@e", empresaId), ("@s", sucursalId));
        return n > 0 ? [Texto(n)] : [];
    }

    private static string Texto(long n) => $"Hay {n} órdenes de servicio abiertas.";
}

/// <summary>La evidencia de la autorización del cliente (firma o captura del mensaje): <c>tal_orden_autorizacion</c> (SPEC-TAL-001 §6.1 punto 6; IT-519). Se ve solo con <c>tal.orden.consultar_todas</c>.</summary>
public sealed class ArchivosDeAutorizacion(ComandosSql sql, IContextoOperacion contexto, AlcanceDelTecnico alcance) : ArchivosDeOrden(sql, contexto, alcance)
{
    public const string NombreDeEntidad = "tal_orden_autorizacion";

    public override string Entidad => NombreDeEntidad;

    public override string PermisoDeCarga => PermisosDeTaller.PresupuestoRegistrarAutorizacion;

    public override string PermisoDeLectura => PermisosDeTaller.OrdenConsultarTodas;
}

/// <summary>Fotografías del trabajo y de las incidencias (SPEC-TAL-003 §6.1 punto 10; IT-530, OC-15): entidad <c>tal_orden_proceso</c> con la orden como entidad; carga quien registra actividades, lee quien consulta la orden.</summary>
public sealed class ArchivosDeProceso(ComandosSql sql, IContextoOperacion contexto, AlcanceDelTecnico alcance) : ArchivosDeOrden(sql, contexto, alcance)
{
    public const string NombreDeEntidad = "tal_orden_proceso";

    public override string Entidad => NombreDeEntidad;

    public override string PermisoDeCarga => PermisosDeTaller.ActividadRegistrar;

    public override string PermisoDeLectura => PermisosDeTaller.OrdenConsultar;
}

/// <summary>Fotografías del control de calidad (SPEC-TAL-004 §6.1 punto 4; IT-536, OC-17): entidad <c>tal_orden_terminado</c>; carga quien libera calidad, lee quien consulta la orden.</summary>
public sealed class ArchivosDeTerminado(ComandosSql sql, IContextoOperacion contexto, AlcanceDelTecnico alcance) : ArchivosDeOrden(sql, contexto, alcance)
{
    public const string NombreDeEntidad = "tal_orden_terminado";

    public override string Entidad => NombreDeEntidad;

    public override string PermisoDeCarga => PermisosDeTaller.CalidadLiberar;

    public override string PermisoDeLectura => PermisosDeTaller.OrdenConsultar;
}

/// <summary>La aceptación firmada de la entrega, en pantalla o en papel digitalizado (SPEC-TAL-004 §6.1 punto 8; IT-553): <c>tal_orden_firma_entrega</c>. Carga quien entrega; se ve solo con <c>tal.orden.consultar_todas</c>.</summary>
public sealed class ArchivosDeFirmaDeEntrega(ComandosSql sql, IContextoOperacion contexto, AlcanceDelTecnico alcance) : ArchivosDeOrden(sql, contexto, alcance)
{
    public const string NombreDeEntidad = "tal_orden_firma_entrega";

    public override string Entidad => NombreDeEntidad;

    public override string PermisoDeCarga => PermisosDeTaller.OrdenEntregar;

    public override string PermisoDeLectura => PermisosDeTaller.OrdenConsultarTodas;
}

/// <summary>Fotografías de la entrega (SPEC-TAL-004 §12; IT-573): entidad <c>tal_orden_entrega</c>; carga quien entrega, lee quien consulta la orden. Opcionales: <c>POST …/entregar</c> no las pide.</summary>
public sealed class ArchivosDeEntrega(ComandosSql sql, IContextoOperacion contexto, AlcanceDelTecnico alcance) : ArchivosDeOrden(sql, contexto, alcance)
{
    public const string NombreDeEntidad = "tal_orden_entrega";

    public override string Entidad => NombreDeEntidad;

    public override string PermisoDeCarga => PermisosDeTaller.OrdenEntregar;

    public override string PermisoDeLectura => PermisosDeTaller.OrdenConsultar;
}

/// <summary>
/// Fotografías de un hallazgo del diagnóstico (SPEC-TAL-002 §6; SPEC-TAL-001:434; IT-782): entidad <c>tal_hallazgo</c> con el hallazgo como entidad. El hallazgo debe ser de la empresa y de la sucursal de la sesión
/// (BR-CORE-001, BR-CORE-002) y su orden debe estar al alcance del usuario (<see cref="AlcanceDelTecnico"/>). Carga quien registra el diagnóstico; lee quien consulta la orden.
/// </summary>
public sealed class ArchivosDeHallazgo(ComandosSql sql, IContextoOperacion contexto, AlcanceDelTecnico alcance) : IEntidadConArchivos
{
    public const string NombreDeEntidad = "tal_hallazgo";

    public string Entidad => NombreDeEntidad;

    public AlcanceDeArchivos Alcance => AlcanceDeArchivos.Sucursal;

    public string PermisoDeCarga => PermisosDeTaller.DiagnosticoRegistrar;

    public string PermisoDeLectura => PermisosDeTaller.OrdenConsultar;

    public async Task<bool> ExisteAsync(Guid empresaId, Guid entidadId, CancellationToken cancelacion)
    {
        var sesion = contexto.Sesion;
        if (sesion is null || empresaId != sesion.EmpresaId)
        {
            return false;
        }

        var ordenes = await sql.ListarAsync(
            "SELECT orden_id FROM tal_hallazgo WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", l => l.GetGuid(0), cancelacion, ("@i", entidadId), ("@e", empresaId), ("@s", sesion.SucursalId));
        return ordenes.Count == 1 && await alcance.PuedeAsync(ordenes[0], cancelacion);
    }
}
