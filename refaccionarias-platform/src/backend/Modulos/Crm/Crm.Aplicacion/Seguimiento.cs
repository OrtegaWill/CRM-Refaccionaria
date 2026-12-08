using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

public sealed record FuenteDto(string Tipo, string Titulo);

public sealed record UltimaInteraccionDto(Guid Id, string Tipo, DateTimeOffset Momento, PersonaDto Autor);

public sealed record TareaAbiertaDto(Guid Id, string Asunto, DateOnly FechaCompromiso, string? Vencimiento);

public sealed record FilaDeSeguimientoDto(
    string Tipo, Guid Id, string Folio, PersonaDto Tercero, PersonaDto? Responsable, decimal Importe, string Moneda, DateOnly? VigenteHasta, string Estado, bool PorVencer,
    UltimaInteraccionDto? UltimaInteraccion, TareaAbiertaDto? TareaAbierta);

public sealed record SeguimientoDto(IReadOnlyList<FuenteDto> Fuentes, string? Tipo, string Vista, IReadOnlyList<FilaDeSeguimientoDto> Datos, int Pagina, int Tamano, int Total);

public sealed record FiltroDeSeguimientoCrm(string? Tipo, string? Vista, Guid? ResponsableId, Guid? TerceroId);

/// <summary>
/// Seguimiento de documentos (SPEC-CRM-001 §6.1 punto 5, ruta 12): la fuente pagina y ordena; CRM agrega lo suyo con una consulta por tabla para los identificadores de la página. Una fuente
/// sirve solo si su módulo está habilitado y el usuario tiene su permiso; ve todos solo con los dos permisos (el de CRM y el de la fuente).
/// </summary>
public sealed class ConsultarSeguimiento(ComandosSql sql, IUsuarios usuarios, ITerceros terceros, ApoyoDeSeguimiento apoyo)
{
    public async Task<Resultado<SeguimientoDto>> EjecutarAsync(SesionActual sesion, FiltroDeSeguimientoCrm filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (await apoyo.ExigirAlgunoAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<SeguimientoDto>(sinPermiso);
        }

        var vista = filtro.Vista ?? "abiertos";
        VistaDeSeguimiento? vistaDeFuente = vista switch
        {
            "abiertos" => VistaDeSeguimiento.Abiertos,
            "porVencer" => VistaDeSeguimiento.PorVencer,
            "vencidos" => VistaDeSeguimiento.Vencidos,
            _ => null,
        };
        if (vistaDeFuente is null)
        {
            return Resultado.Fallo<SeguimientoDto>(ErroresCrm.DatoInvalido("vista", "Es abiertos, porVencer o vencidos."));
        }

        var fuentes = await apoyo.FuentesAsync(sesion, cancelacion);
        var lista = fuentes.Select(f => new FuenteDto(f.Fuente.Tipo, f.Fuente.Titulo)).ToList();
        if (fuentes.Count == 0)
        {
            return filtro.Tipo is null
                ? Resultado.Correcto(new SeguimientoDto(lista, null, vista, [], pagina.Pagina, pagina.Tamano, 0))
                : Resultado.Fallo<SeguimientoDto>(ErroresCrm.DatoInvalido("tipo", "No es una fuente disponible."));
        }

        var elegida = filtro.Tipo is null ? fuentes[0] : fuentes.FirstOrDefault(f => f.Fuente.Tipo == filtro.Tipo);
        if (elegida is null)
        {
            return Resultado.Fallo<SeguimientoDto>(ErroresCrm.DatoInvalido("tipo", "No es una fuente disponible."));
        }

        if (elegida.Alcance.SoloResponsableId is { } propio && filtro.ResponsableId is { } otro && otro != propio)
        {
            return Resultado.Fallo<SeguimientoDto>(ErroresCrm.PermisoDenegado());
        }

        var hoy = await apoyo.HoyAsync(cancelacion);
        var dias = await apoyo.DiasPorVencerAsync(cancelacion);
        var diasVencidos = await apoyo.DiasVencidosAsync(cancelacion);
        var datos = await elegida.Fuente.ListarAsync(
            elegida.Alcance, new FiltroDeSeguimiento(vistaDeFuente.Value, hoy, dias, diasVencidos, filtro.ResponsableId, filtro.TerceroId), pagina.Saltar, pagina.Tamano, cancelacion);
        if (datos.Elementos.Count == 0)
        {
            return Resultado.Correcto(new SeguimientoDto(lista, elegida.Fuente.Tipo, vista, [], pagina.Pagina, pagina.Tamano, datos.Total));
        }

        var ids = datos.Elementos.Select(d => d.Id).ToList();
        var marcas = Utiles.ListaDeParametros("@d", ids.Count);
        var p = Utiles.Parametros("@d", ids).Con(("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@tipo", elegida.Fuente.Tipo));
        var interacciones = (await sql.ListarAsync(
            "SELECT id, relacionado_id, tipo, momento, creado_por FROM (SELECT id, relacionado_id, tipo, momento, creado_por, "
            + "ROW_NUMBER() OVER (PARTITION BY relacionado_id ORDER BY momento DESC, id DESC) AS orden FROM crm_interaccion "
            + $"WHERE empresa_id = @e AND relacionado_tipo = @tipo AND relacionado_id IN ({marcas})) x WHERE orden = 1",
            l => (Id: l.GetGuid(0), Documento: l.GetGuid(1), Tipo: l.GetString(2), Momento: Utiles.Fecha(l, 3), Autor: l.GetGuid(4)), cancelacion, p)).ToDictionary(x => x.Documento);
        var tareas = (await sql.ListarAsync(
            "SELECT id, relacionado_id, asunto, fecha_compromiso FROM (SELECT id, relacionado_id, asunto, fecha_compromiso, "
            + "ROW_NUMBER() OVER (PARTITION BY relacionado_id ORDER BY fecha_compromiso, id) AS orden FROM crm_tarea "
            + $"WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' AND relacionado_tipo = @tipo AND relacionado_id IN ({marcas})) x WHERE orden = 1",
            l => (Id: l.GetGuid(0), Documento: l.GetGuid(1), Asunto: l.GetString(2), Fecha: Utiles.DiaDe(l, 3)), cancelacion, p)).ToDictionary(x => x.Documento);

        var nombres = new Nombres(usuarios, terceros);
        await nombres.CargarAsync(sesion.EmpresaId, datos.Elementos.Select(d => d.ResponsableId).Concat(interacciones.Values.Select(i => (Guid?)i.Autor)), [], cancelacion);
        var filas = datos.Elementos.Select(d =>
        {
            var tieneI = interacciones.TryGetValue(d.Id, out var i);
            var tieneT = tareas.TryGetValue(d.Id, out var t);
            var porVencer = d.Estado == "abierta" && d.VigenteHasta is { } v && v >= hoy && v <= hoy.AddDays(dias);
            return new FilaDeSeguimientoDto(
                elegida.Fuente.Tipo, d.Id, d.Folio, new PersonaDto(d.TerceroId, d.TerceroNombre), nombres.UsuarioONulo(d.ResponsableId), d.Importe, d.Moneda, d.VigenteHasta, d.Estado, porVencer,
                !tieneI ? null : new UltimaInteraccionDto(i.Id, i.Tipo, i.Momento, nombres.Usuario(i.Autor)),
                !tieneT ? null : new TareaAbiertaDto(t.Id, t.Asunto, t.Fecha, ReglasDeSeguimiento.Vencimiento(ReglasDeSeguimiento.Abierta, t.Fecha, hoy, dias)));
        }).ToList();
        return Resultado.Correcto(new SeguimientoDto(lista, elegida.Fuente.Tipo, vista, filas, pagina.Pagina, pagina.Tamano, datos.Total));
    }
}

public sealed record PeriodoDeIndicadoresDto(DateOnly Desde, DateOnly Hasta, string Zona);

public sealed record TareasDeResponsableDto(PersonaDto Responsable, int Abiertas, int Vencidas);

public sealed record IndicadoresDeTareasDto(int Abiertas, int Vencidas, IReadOnlyList<TareasDeResponsableDto> PorResponsable);

public sealed record IndicadorDeDocumentoDto(string Tipo, string Titulo, int Convertidas, int Vencidas, int Perdidas, int Cerradas, decimal? Conversion);

public sealed record OportunidadesDeEtapaDto(EtapaResumenDto Etapa, int Orden, int Oportunidades);

public sealed record UltimaCompraDto(string Folio, DateOnly Fecha, decimal Total, string Moneda);

public sealed record ClienteSinCompraDto(Guid TerceroId, string Nombre, UltimaCompraDto? UltimaCompra);

/// <summary>Clientes sin compra en <c>Dias</c> días (N lo eligió quien consultó): <c>UltimaCompra</c> nula = nunca compró. <c>Total</c> es de todas las páginas.</summary>
public sealed record ClientesSinCompraDto(int Dias, int Total, int Pagina, int Tamano, IReadOnlyList<ClienteSinCompraDto> Elementos);

/// <summary><c>ClientesSinCompra</c> es nulo cuando no llegó N o ningún módulo ofrece compras (sin valor por omisión).</summary>
public sealed record IndicadoresDto(
    PeriodoDeIndicadoresDto Periodo, IndicadoresDeTareasDto Tareas, IReadOnlyList<IndicadorDeDocumentoDto> Documentos, IReadOnlyList<OportunidadesDeEtapaDto> OportunidadesPorEtapa,
    ClientesSinCompraDto? ClientesSinCompra);

/// <summary>
/// Indicadores (SPEC-CRM-001 §6.1 punto 5, ruta 13): las tareas son «al momento» y de la sucursal de la sesión; los documentos, del periodo, con sus dos fechas obligatorias e inclusivas.
/// Solo con <c>crm.actividad.consultar_todas</c>; cada fuente solo con su <c>PermisoVerTodos</c>.
/// </summary>
public sealed class ConsultarIndicadores(
    ComandosSql sql, IUsuarios usuarios, ITerceros terceros, IPeriodosDeReporte periodos, ApoyoDeSeguimiento apoyo, ICriteriosDeSegmento clientes, IEnumerable<IComprasDeTerceros> compras,
    IModulosHabilitados habilitados)
{
    private const int LoteDeClientes = 200;

    public const int MaximoDias = 366;

    public async Task<Resultado<IndicadoresDto>> EjecutarAsync(SesionActual sesion, DateOnly? desde, DateOnly? hasta, int? diasSinCompra, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await apoyo.PuedeVerTodasAsync(cancelacion))
        {
            return Resultado.Fallo<IndicadoresDto>(ErroresCrm.PermisoDenegado());
        }

        var errores = new List<DetalleError>();
        if (desde is null)
        {
            errores.Add(new DetalleError("desde", "Es obligatoria."));
        }

        if (hasta is null)
        {
            errores.Add(new DetalleError("hasta", "Es obligatoria."));
        }

        if (desde is { } d && hasta is { } h && (h < d || h.DayNumber - d.DayNumber + 1 > MaximoDias))
        {
            errores.Add(new DetalleError("hasta", $"Debe ser igual o posterior a desde y el periodo no puede pasar de {MaximoDias} días."));
        }

        var hoy = await apoyo.HoyAsync(cancelacion);
        if (diasSinCompra is { } n && (n < 1 || n > hoy.DayNumber))
        {
            errores.Add(new DetalleError("diasSinCompra", "Debe ser un número de días de 1 en adelante y no remontarse antes del año 1."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<IndicadoresDto>(ErroresCrm.DatosInvalidos(errores));
        }

        var periodo = await periodos.ResolverAsync(sesion.EmpresaId, sesion.SucursalId, desde!.Value, hasta!.Value, cancelacion);
        var porResponsable = await sql.ListarAsync(
            "SELECT responsable_id, COUNT(*), COALESCE(SUM(fecha_compromiso < @hoy), 0) FROM crm_tarea WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' GROUP BY responsable_id",
            l => (Id: l.GetGuid(0), Abiertas: Convert.ToInt32(l.GetValue(1)), Vencidas: Convert.ToInt32(l.GetValue(2))), cancelacion,
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@hoy", Utiles.Dia(hoy)));
        var nombres = new Nombres(usuarios, terceros);
        await nombres.CargarAsync(sesion.EmpresaId, porResponsable.Select(r => (Guid?)r.Id), [], cancelacion);
        var filas = porResponsable.Select(r => new TareasDeResponsableDto(nombres.Usuario(r.Id), r.Abiertas, r.Vencidas))
            .OrderByDescending(r => r.Vencidas).ThenBy(r => r.Responsable.Nombre, StringComparer.CurrentCulture).ThenBy(r => r.Responsable.Id).ToList();

        var documentos = new List<IndicadorDeDocumentoDto>();
        foreach (var fuente in await apoyo.FuentesParaIndicadoresAsync(sesion, cancelacion))
        {
            var c = await fuente.CierresAsync(
                new AlcanceDeSeguimiento(sesion.EmpresaId, sesion.SucursalId, null), new PeriodoDeCierres(periodo.Desde, periodo.Hasta, periodo.Inicio, periodo.FinExcluido, hoy), cancelacion);
            var cerradas = c.Convertidos + c.Vencidos + c.Perdidos;
            decimal? conversion = cerradas == 0 ? null : Math.Round(100m * c.Convertidos / cerradas, 2, MidpointRounding.AwayFromZero);
            documentos.Add(new IndicadorDeDocumentoDto(fuente.Tipo, fuente.Titulo, c.Convertidos, c.Vencidos, c.Perdidos, cerradas, conversion));
        }

        var porEtapa = await OportunidadesPorEtapaAsync(sesion, cancelacion);
        ClientesSinCompraDto? sinCompra = null;
        if (diasSinCompra is { } dias)
        {
            var r = await ClientesSinCompraAsync(sesion, hoy, dias, pagina, cancelacion);
            if (!r.EsCorrecto)
            {
                return Resultado.Fallo<IndicadoresDto>(r.Error!);
            }

            sinCompra = r.Valor;
        }

        return Resultado.Correcto(new IndicadoresDto(
            new PeriodoDeIndicadoresDto(periodo.Desde, periodo.Hasta, periodo.Zona), new IndicadoresDeTareasDto(filas.Sum(f => f.Abiertas), filas.Sum(f => f.Vencidas), filas), documentos, porEtapa, sinCompra));
    }

    /// <summary>Oportunidades abiertas de la sucursal por etapa (toda la sucursal: la ruta exige <c>consultar_todas</c>). Cuántas, no cuánto: no suma dinero.</summary>
    private async Task<IReadOnlyList<OportunidadesDeEtapaDto>> OportunidadesPorEtapaAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        var filas = await ConsultasDeEmbudo.AbiertasPorEtapaAsync(sql, sesion, true, cancelacion);
        var etapas = await ConsultasDeEmbudo.EtapasAbiertasAsync(sql, sesion.EmpresaId, [.. filas.Select(f => f.EtapaId).Distinct()], cancelacion);
        return [.. etapas.Select(e => new OportunidadesDeEtapaDto(new EtapaResumenDto(e.Id, e.Nombre, e.Tipo), e.Orden, filas.Where(f => f.EtapaId == e.Id).Sum(f => f.Oportunidades)))];
    }

    /// <summary>
    /// Terceros con rol <c>cliente</c> (TER) cuya última compra (por el puerto de compras, en la empresa y la sucursal de la sesión) fue hace <paramref name="dias"/> días o más, o que nunca compraron.
    /// Sin ningún módulo que ofrezca compras habilitado, no hay dato y la sección no se calcula (nulo), nunca se inventa.
    /// </summary>
    private async Task<Resultado<ClientesSinCompraDto?>> ClientesSinCompraAsync(SesionActual sesion, DateOnly hoy, int dias, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        IComprasDeTerceros? fuente = null;
        foreach (var candidata in compras.OrderBy(c => c.Modulo, StringComparer.Ordinal))
        {
            if (await habilitados.EstaHabilitadoAsync(candidata.Modulo, sesion, cancelacion))
            {
                fuente = candidata;
                break;
            }
        }

        if (fuente is null)
        {
            return Resultado.Correcto<ClientesSinCompraDto?>(null);
        }

        var alcance = new AlcanceDeCompras(sesion.EmpresaId, sesion.SucursalId);
        var limite = hoy.AddDays(-dias);
        var elementos = new List<ClienteSinCompraDto>();
        var total = 0;
        for (var saltar = 0; ; saltar += LoteDeClientes)
        {
            var lote = await clientes.ListarAsync(sesion.EmpresaId, new CriteriosDeTer(null, [ReglasDeProspectos.RolCliente], null), saltar, LoteDeClientes, cancelacion);
            if (!lote.EsCorrecto)
            {
                return Resultado.Fallo<ClientesSinCompraDto?>(lote.Error!);
            }

            var ultimas = await fuente.UltimasComprasAsync(alcance, [.. lote.Valor.Elementos.Select(t => t.TerceroId)], cancelacion);
            foreach (var cliente in lote.Valor.Elementos)
            {
                var compro = ultimas.TryGetValue(cliente.TerceroId, out var ultima);
                if (compro && ultima!.Fecha > limite)
                {
                    continue;
                }

                if (total >= pagina.Saltar && elementos.Count < pagina.Tamano)
                {
                    elementos.Add(new ClienteSinCompraDto(cliente.TerceroId, cliente.Nombre, compro ? new UltimaCompraDto(ultima!.Folio, ultima.Fecha, ultima.Total, ultima.Moneda) : null));
                }

                total++;
            }

            if (lote.Valor.Elementos.Count == 0 || saltar + LoteDeClientes >= lote.Valor.Total)
            {
                break;
            }
        }

        return Resultado.Correcto<ClientesSinCompraDto?>(new ClientesSinCompraDto(dias, total, pagina.Pagina, pagina.Tamano, elementos));
    }
}
