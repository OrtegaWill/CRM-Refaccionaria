using System.Data.Common;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary><c>EnTransito</c> es derivado (D-T06): enviado menos recibido menos dañado mientras el traspaso siga abierto, y cero al cerrarse. <c>CostoEnvio</c> solo con <c>cat.costo.consultar</c>.</summary>
public sealed record LineaDeTraspasoEntranteDto(
    Guid Id, Guid ConceptoId, string Codigo, string Nombre, decimal CantidadEnviada, decimal CantidadRecibida, decimal CantidadDanada, decimal EnTransito, decimal? CostoEnvio);

/// <summary>El traspaso que otra sucursal envió, tal como llegó por evento: de solo lectura. <c>Folio</c> es el de la sucursal que lo envió.</summary>
public sealed record TraspasoEntranteDto(
    Guid Id, string Folio, Guid SucursalOrigenId, Guid? SolicitudId, Guid? AlmacenDestinoId, string Estado, string? Motivo, DateTimeOffset EnviadoEn, DateTimeOffset RecibidoEn,
    IReadOnlyList<LineaDeTraspasoEntranteDto> Lineas, int Version);

/// <summary>
/// Traspasos por recibir (SPEC-INV-003 §5.1; IT-456): los envíos de otras sucursales que esta ya conoce. Solo lectura; recibir es de IN4. Pide <c>inv.traspaso.recibir</c>. El tránsito se deriva de las
/// líneas (D-T06), no de <c>inv_saldo</c>. Toda lectura filtra por empresa y sucursal de la sesión: el de otra sucursal o empresa no existe (404).
/// </summary>
public sealed class ConsultarTraspasosEntrantes(ComandosSql sql, IConceptos conceptos, IPermisos permisos)
{
    private const string Seleccion =
        "SELECT id, folio_origen, sucursal_origen_id, solicitud_id, almacen_destino_id, estado, motivo, enviado_en, recibido_en, version FROM inv_traspaso_entrante t ";

    private sealed record Fila(Guid Id, string Folio, Guid Origen, Guid? Solicitud, Guid? Almacen, string Estado, string? Motivo, DateTimeOffset Enviado, DateTimeOffset Recibido, int Version);

    private static Fila Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetGuid(2), Lectura.GuidONulo(l, 3), Lectura.GuidONulo(l, 4), l.GetString(5), Lectura.TextoONulo(l, 6), ComandosSql.Fecha(l, 7), ComandosSql.Fecha(l, 8), l.GetInt32(9));

    private async Task<TraspasoEntranteDto> ComoDtoAsync(SesionActual sesion, Fila f, bool verCosto, CancellationToken ct)
    {
        var lineas = await sql.ListarAsync(
            "SELECT id, concepto_id, cantidad_enviada, cantidad_recibida, cantidad_danada, costo_envio FROM inv_traspaso_entrante_linea WHERE traspaso_entrante_id = @t AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id",
            l => (Id: l.GetGuid(0), Concepto: l.GetGuid(1), Enviada: l.GetDecimal(2), Recibida: l.GetDecimal(3), Danada: l.GetDecimal(4), Costo: l.GetDecimal(5)), ct,
            ("@t", f.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.Concepto).Distinct()], ct);
        return new TraspasoEntranteDto(
            f.Id, f.Folio, f.Origen, f.Solicitud, f.Almacen, Nombres.Camel(f.Estado), f.Motivo, f.Enviado, f.Recibido,
            [.. lineas.Where(l => nombres.ContainsKey(l.Concepto)).Select(l => new LineaDeTraspasoEntranteDto(
                l.Id, l.Concepto, nombres[l.Concepto].Codigo, nombres[l.Concepto].Nombre, Utiles.Cuatro(l.Enviada), Utiles.Cuatro(l.Recibida), Utiles.Cuatro(l.Danada),
                f.Estado == "cerrado" ? 0m : Utiles.Cuatro(l.Enviada - l.Recibida - l.Danada), verCosto ? Utiles.Cuatro(l.Costo) : null))],
            f.Version);
    }

    private Task<bool> VerCostoAsync(CancellationToken ct) => permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);

    public async Task<Resultado<TraspasoEntranteDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var f = await sql.PrimeroAsync(Seleccion + "WHERE t.id = @id AND t.empresa_id = @e AND t.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<TraspasoEntranteDto>(ErroresInventarios.NoExiste()) : Resultado.Correcto(await ComoDtoAsync(sesion, f, await VerCostoAsync(ct), ct));
    }

    public async Task<Resultado<PaginaDeDatos<TraspasoEntranteDto>>> ListarAsync(SesionActual sesion, string? estado, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var porEstado = estado is null ? null : Nombres.Serpiente(estado);
        if (porEstado is not null and not ("enviado" or "recibido_parcial" or "recibido" or "cerrado"))
        {
            return Resultado.Fallo<PaginaDeDatos<TraspasoEntranteDto>>(ErroresInventarios.DatoInvalido("estado", "Estado no válido."));
        }

        const string Filtro = " WHERE t.empresa_id = @e AND t.sucursal_id = @s AND (@est IS NULL OR t.estado = @est)";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@est", porEstado)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_traspaso_entrante t" + Filtro, ct, p);
        var filas = await sql.ListarAsync(Seleccion + Filtro + " ORDER BY t.enviado_en DESC, t.id DESC LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var verCosto = await VerCostoAsync(ct);
        var datos = new List<TraspasoEntranteDto>();
        foreach (var f in filas)
        {
            datos.Add(await ComoDtoAsync(sesion, f, verCosto, ct));
        }

        return Resultado.Correcto(new PaginaDeDatos<TraspasoEntranteDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }
}
