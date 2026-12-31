using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>La empresa y la sucursal adoptadas; <paramref name="Creada"/> es falso cuando la misma ficha ya se había adoptado y nada se escribió.</summary>
public sealed record SucursalAdoptada(bool Creada, EmpresaDto Empresa, SucursalDto Sucursal);

/// <summary>
/// Adopta en el central la sucursal que ya opera (SPEC-SYN-002 §8.6 paso 1; SPEC-SYN-003 §7.1; IT-727c): la empresa y la sucursal nacen con los
/// identificadores de la ficha, sin series de folio (llegan con la línea base), y queda la marca de adopción. La organización sale de la sesión; una
/// ficha de otra organización no existe (PS-54). Todo en una transacción con la fila de la organización bloqueada: dos peticiones van una tras otra.
/// </summary>
public sealed class AdoptarSucursal(
    IConexionOperacion operacion,
    ComandosSql sql,
    IRepositorioOrganizaciones organizaciones,
    IRepositorioEmpresas empresas,
    IRepositorioSucursales sucursales,
    ILicencias licencias,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public const string EntidadDeBitacora = "core_adopcion";

    public Task<Resultado<SucursalAdoptada>> EjecutarAsync(Guid organizacionId, JsonElement ficha, OrigenDelCambio origen, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(origen);
        if (!FichaDeAdopcion.TryLeer(ficha, out var leida))
        {
            return Task.FromResult(Resultado.Fallo<SucursalAdoptada>(FichaNoValida()));
        }

        // Antes de consultar nada: una ficha de otra organización responde como inexistente.
        return leida!.Organizacion.Id != organizacionId
            ? Task.FromResult(Resultado.Fallo<SucursalAdoptada>(ErroresCore.NoExiste("Organización")))
            : operacion.EjecutarAsync(ct => AdoptarAsync(leida, origen, ct), cancelacion);
    }

    public static ErrorRegla FichaNoValida() =>
        ErroresCore.DatosInvalidos([new DetalleError("ficha", "La ficha de adopción no está completa, es de otro formato o se alteró al copiarla.")]);

    private async Task<Resultado<SucursalAdoptada>> AdoptarAsync(FichaDeAdopcion ficha, OrigenDelCambio origen, CancellationToken ct)
    {
        var organizacionId = ficha.Organizacion.Id;
        var (e, s) = (ficha.Empresa, ficha.Sucursal);
        if (await sql.EscalarAsync("SELECT 1 FROM core_organizacion WHERE id = @o FOR UPDATE", ct, ("@o", organizacionId)) is null)
        {
            return Resultado.Fallo<SucursalAdoptada>(ErroresCore.NoExiste("Organización"));
        }

        var previas = await sql.ListarAsync(
            "SELECT empresa_id, sucursal_id, resumen FROM core_adopcion WHERE organizacion_id = @o",
            l => (EmpresaId: l.GetGuid(0), SucursalId: l.GetGuid(1), Resumen: l.GetString(2)), ct, ("@o", organizacionId));
        if (previas.Count > 0 && previas[0] == (e.Id, s.Id, ficha.Resumen))
        {
            var empresaGuardada = await empresas.BuscarAsync(organizacionId, e.Id, ct);
            var sucursalGuardada = await sucursales.BuscarAsync(e.Id, s.Id, ct);
            return Resultado.Correcto(new SucursalAdoptada(
                false, EmpresaDto.De(empresaGuardada!), SucursalDto.De(sucursalGuardada!, empresaGuardada!.ZonaHoraria)));
        }

        // Un identificador que ya existe nunca se toma ni se cambia, sea de quien sea; la respuesta no dice de quién es.
        if (await sql.EscalarAsync("SELECT 1 FROM core_empresa WHERE id = @e", ct, ("@e", e.Id)) is not null
            || await sql.EscalarAsync("SELECT 1 FROM core_sucursal WHERE id = @s", ct, ("@s", s.Id)) is not null)
        {
            return Resultado.Fallo<SucursalAdoptada>(ErroresCore.AdopcionIdentificadorEnUso());
        }

        if (previas.Count > 0 || await sql.ContarAsync("SELECT COUNT(*) FROM core_empresa WHERE organizacion_id = @o", ct, ("@o", organizacionId)) > 0)
        {
            return Resultado.Fallo<SucursalAdoptada>(ErroresCore.AdopcionOrganizacionConDatos());
        }

        var ahora = reloj.Ahora;
        var empresa = Empresa.Crear(e.Id, organizacionId, e.RazonSocial, e.IdentificadorFiscal, e.Moneda, e.ZonaHoraria, e.PreciosConImpuesto, ahora, origen);
        if (!empresa.EsCorrecto)
        {
            return Resultado.Fallo<SucursalAdoptada>(empresa.Error!);
        }

        var sucursal = Sucursal.Crear(s.Id, e.Id, s.Codigo, s.Nombre, ahora, origen, s.ZonaHoraria);
        if (!sucursal.EsCorrecto)
        {
            return Resultado.Fallo<SucursalAdoptada>(sucursal.Error!);
        }

        try
        {
            await empresas.AgregarAsync(empresa.Valor, ct);
            await organizaciones.AsignarDuenaSiFaltaAsync(organizacionId, e.Id, ahora, origen, ct);

            // El mismo tope de licencia que el alta de una sucursal (IT-685, SPEC-SYN-004 §8).
            var cabe = await licencias.PuedeAgregarAsync(CodigosDeTope.Sucursales, new LugarDelAlta(organizacionId, e.Id, null), repone: false, ct);
            if (!cabe.EsCorrecto)
            {
                return Resultado.Fallo<SucursalAdoptada>(cabe.Error!);
            }

            // Sin series de folio: las trae la línea base con los identificadores de la sucursal.
            await sucursales.AgregarAsync(sucursal.Valor, ct);
        }
        catch (ConflictoDeUnicidadException)
        {
            // Otra organización tomó el mismo identificador al mismo tiempo.
            return Resultado.Fallo<SucursalAdoptada>(ErroresCore.AdopcionIdentificadorEnUso());
        }

        var id = identificadores.Nuevo();
        _ = await sql.EjecutarAsync(
            "INSERT INTO core_adopcion (id, organizacion_id, empresa_id, sucursal_id, resumen, creado_en, creado_por) VALUES (@id, @o, @e, @s, @r, @t, @u)",
            ct, ("@id", id), ("@o", organizacionId), ("@e", e.Id), ("@s", s.Id), ("@r", ficha.Resumen), ("@t", Hora.Truncar(ahora)), ("@u", origen.UsuarioId));
        await EscritorDeBitacora.EscribirAsync(
            operacion, EntidadDeBitacora, id, "adoptar", null,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?>
            {
                ["organizacionId"] = organizacionId,
                ["empresaId"] = e.Id,
                ["sucursalId"] = s.Id,
                ["resumen"] = ficha.Resumen,
            }),
            origen.UsuarioId, origen.DispositivoId, null, ct, e.Id, s.Id, ahora);
        return Resultado.Correcto(new SucursalAdoptada(true, EmpresaDto.De(empresa.Valor), SucursalDto.De(sucursal.Valor, empresa.Valor.ZonaHoraria)));
    }
}

/// <summary>
/// Lo adoptado que aún espera su línea base (§8.6): una fila de <c>core_adopcion</c> sin línea base aceptada en SYN. Sin quien responda por las líneas
/// base, lo adoptado sigue pendiente (nunca se abre por omisión). En una sucursal la tabla está vacía y nada se consulta a SYN.
/// </summary>
public sealed class Adopciones(ComandosSql sql, IEnumerable<ILineaBaseDeAdopcion> lineasBase) : IAdopciones
{
    public Task<bool> LineaBasePendienteAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion) =>
        PendienteAsync("empresa_id = @e AND sucursal_id = @s", cancelacion, ("@e", empresaId), ("@s", sucursalId));

    public Task<bool> EmpresaPendienteAsync(Guid empresaId, CancellationToken cancelacion) =>
        PendienteAsync("empresa_id = @e", cancelacion, ("@e", empresaId));

    /// <summary>La empresa y la sucursal pendientes de la organización (hay una adopción como máximo), o nulo.</summary>
    public async Task<(Guid EmpresaId, Guid SucursalId)?> DeLaOrganizacionAsync(Guid organizacionId, CancellationToken cancelacion)
    {
        var filas = await FilasAsync("organizacion_id = @o", cancelacion, ("@o", organizacionId));
        return filas.Count > 0 && !await AceptadaAsync(filas[0], cancelacion) ? filas[0] : null;
    }

    private async Task<bool> PendienteAsync(string filtro, CancellationToken cancelacion, params (string Nombre, object? Valor)[] parametros)
    {
        var filas = await FilasAsync(filtro, cancelacion, parametros);
        return filas.Count > 0 && !await AceptadaAsync(filas[0], cancelacion);
    }

    private Task<IReadOnlyList<(Guid EmpresaId, Guid SucursalId)>> FilasAsync(string filtro, CancellationToken cancelacion, params (string Nombre, object? Valor)[] parametros) =>
        sql.ListarAsync($"SELECT empresa_id, sucursal_id FROM core_adopcion WHERE {filtro}", l => (l.GetGuid(0), l.GetGuid(1)), cancelacion, parametros);

    private async Task<bool> AceptadaAsync((Guid EmpresaId, Guid SucursalId) adoptada, CancellationToken cancelacion)
    {
        foreach (var lineaBase in lineasBase)
        {
            return await lineaBase.AceptadaAsync(adoptada.EmpresaId, adoptada.SucursalId, cancelacion);
        }

        return false;
    }
}
