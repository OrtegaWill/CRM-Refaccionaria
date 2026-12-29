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
            FiltroDeEstado.Todos => VistaDeSeguimiento.Todos,
            _ => null,
        };
        if (vistaDeFuente is null)
        {
            return Resultado.Fallo<SeguimientoDto>(ErroresCrm.DatoInvalido("vista", "Es abiertos, porVencer, vencidos o todos."));
        }

        var fuentes = await apoyo.FuentesAsync(sesion, cancelacion);
        var lista = fuentes.Select(f => new FuenteDto(f.Fuente.Tipo, f.Fuente.Titulo)).ToList();
        if (fuentes.Count == 0)
        {
            return filtro.Tipo is null
                ? Resultado.Correcto(new SeguimientoDto(lista, null, vista, [], pagina.Pagina, pagina.Tamano, 0))
                : Resultado.Fallo<SeguimientoDto>(ErroresCrm.DatoInvalido("tipo", "No es una fuente disponible."));
        }

        // DEC-320 a (Ortega, 2026-12-24): «Todos» junta las fuentes que la sesión puede usar. Sin tipo sigue siendo la primera.
        var todas = filtro.Tipo == FiltroDeEstado.Todos;
        IReadOnlyList<FuenteDisponible> elegidas;
        if (todas)
        {
            // Una fuente donde solo se ve lo propio no tiene nada de otro responsable: no se le pregunta.
            elegidas = [.. fuentes.Where(f => f.Alcance.SoloResponsableId is not { } propio || filtro.ResponsableId is not { } otro || otro == propio)];
        }
        else
        {
            var elegida = filtro.Tipo is null ? fuentes[0] : fuentes.FirstOrDefault(f => f.Fuente.Tipo == filtro.Tipo);
            if (elegida is null)
            {
                return Resultado.Fallo<SeguimientoDto>(ErroresCrm.DatoInvalido("tipo", "No es una fuente disponible."));
            }

            if (elegida.Alcance.SoloResponsableId is { } propio && filtro.ResponsableId is { } otro && otro != propio)
            {
                return Resultado.Fallo<SeguimientoDto>(ErroresCrm.PermisoDenegado());
            }

            elegidas = [elegida];
        }

        var tipoRespuesta = todas ? FiltroDeEstado.Todos : elegidas[0].Fuente.Tipo;
        var hoy = await apoyo.HoyAsync(cancelacion);
        var dias = await apoyo.DiasPorVencerAsync(cancelacion);
        var diasVencidos = await apoyo.DiasVencidosAsync(cancelacion);
        var filtroDeFuente = new FiltroDeSeguimiento(vistaDeFuente.Value, hoy, dias, diasVencidos, filtro.ResponsableId, filtro.TerceroId);
        var (total, pagina1) = elegidas.Count == 1
            ? await UnaFuenteAsync(elegidas[0], filtroDeFuente, pagina, cancelacion)
            : await VariasFuentesAsync(elegidas, filtroDeFuente, pagina, cancelacion);
        if (pagina1.Count == 0)
        {
            return Resultado.Correcto(new SeguimientoDto(lista, tipoRespuesta, vista, [], pagina.Pagina, pagina.Tamano, total));
        }

        var interacciones = new Dictionary<(string Tipo, Guid Id), (Guid Id, Guid Documento, string Tipo, DateTimeOffset Momento, Guid Autor)>();
        var tareas = new Dictionary<(string Tipo, Guid Id), (Guid Id, Guid Documento, string Asunto, DateOnly Fecha)>();
        foreach (var grupo in pagina1.GroupBy(x => x.Tipo))
        {
            var ids = grupo.Select(x => x.Documento.Id).ToList();
            var marcas = Utiles.ListaDeParametros("@d", ids.Count);
            var p = Utiles.Parametros("@d", ids).Con(("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@tipo", grupo.Key));
            foreach (var i in await sql.ListarAsync(
                "SELECT id, relacionado_id, tipo, momento, creado_por FROM (SELECT id, relacionado_id, tipo, momento, creado_por, "
                + "ROW_NUMBER() OVER (PARTITION BY relacionado_id ORDER BY momento DESC, id DESC) AS orden FROM crm_interaccion "
                + $"WHERE empresa_id = @e AND relacionado_tipo = @tipo AND relacionado_id IN ({marcas})) x WHERE orden = 1",
                l => (Id: l.GetGuid(0), Documento: l.GetGuid(1), Tipo: l.GetString(2), Momento: Utiles.Fecha(l, 3), Autor: l.GetGuid(4)), cancelacion, p))
            {
                interacciones[(grupo.Key, i.Documento)] = i;
            }

            foreach (var t in await sql.ListarAsync(
                "SELECT id, relacionado_id, asunto, fecha_compromiso FROM (SELECT id, relacionado_id, asunto, fecha_compromiso, "
                + "ROW_NUMBER() OVER (PARTITION BY relacionado_id ORDER BY fecha_compromiso, id) AS orden FROM crm_tarea "
                + $"WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' AND relacionado_tipo = @tipo AND relacionado_id IN ({marcas})) x WHERE orden = 1",
                l => (Id: l.GetGuid(0), Documento: l.GetGuid(1), Asunto: l.GetString(2), Fecha: Utiles.DiaDe(l, 3)), cancelacion, p))
            {
                tareas[(grupo.Key, t.Documento)] = t;
            }
        }

        var nombres = new Nombres(usuarios, terceros);
        await nombres.CargarAsync(sesion.EmpresaId, pagina1.Select(x => x.Documento.ResponsableId).Concat(interacciones.Values.Select(i => (Guid?)i.Autor)), [], cancelacion);
        var filas = pagina1.Select(x =>
        {
            var d = x.Documento;
            var tieneI = interacciones.TryGetValue((x.Tipo, d.Id), out var i);
            var tieneT = tareas.TryGetValue((x.Tipo, d.Id), out var t);
            var porVencer = d.Estado is not ("vencida" or "convertida" or "perdida" or "rechazada") && d.VigenteHasta is { } v && v >= hoy && v <= hoy.AddDays(dias);
            return new FilaDeSeguimientoDto(
                x.Tipo, d.Id, d.Folio, new PersonaDto(d.TerceroId, d.TerceroNombre), nombres.UsuarioONulo(d.ResponsableId), d.Importe, d.Moneda, d.VigenteHasta, d.Estado, porVencer,
                !tieneI ? null : new UltimaInteraccionDto(i.Id, i.Tipo, i.Momento, nombres.Usuario(i.Autor)),
                !tieneT ? null : new TareaAbiertaDto(t.Id, t.Asunto, t.Fecha, ReglasDeSeguimiento.Vencimiento(ReglasDeSeguimiento.Abierta, t.Fecha, hoy, dias)));
        }).ToList();
        return Resultado.Correcto(new SeguimientoDto(lista, tipoRespuesta, vista, filas, pagina.Pagina, pagina.Tamano, total));
    }

    private static async Task<(int Total, IReadOnlyList<(string Tipo, DocumentoPorSeguir Documento)> Pagina)> UnaFuenteAsync(
        FuenteDisponible f, FiltroDeSeguimiento filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var datos = await f.Fuente.ListarAsync(f.Alcance, filtro, pagina.Saltar, pagina.Tamano, cancelacion);
        return (datos.Total, [.. datos.Elementos.Select(d => (f.Fuente.Tipo, d))]);
    }

    /// <summary>
    /// «Todos»: cada fuente da sus primeros <c>Saltar + Tamano</c> en su propio orden (vigencia y luego id; al revés en «vencidos») y se intercalan por vigencia, sin cambiar el orden
    /// de cada fuente; a igual vigencia va primero la fuente de menor tipo. El total es la suma. Desde la página 2 se cuenta antes (<c>tomar</c> = 0): más allá del final no se piden filas,
    /// y así la <c>pagina</c> que elige el cliente no hace cargar a cada fuente todas las suyas (IT-1177). Es pública para probarla sin base de datos.
    /// </summary>
    public static async Task<(int Total, IReadOnlyList<(string Tipo, DocumentoPorSeguir Documento)> Pagina)> VariasFuentesAsync(
        IReadOnlyList<FuenteDisponible> fuentes, FiltroDeSeguimiento filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(fuentes);
        ArgumentNullException.ThrowIfNull(pagina);
        if (pagina.Saltar > 0)
        {
            var disponibles = 0;
            foreach (var f in fuentes)
            {
                disponibles += (await f.Fuente.ListarAsync(f.Alcance, filtro, 0, 0, cancelacion)).Total;
            }

            if (pagina.Saltar >= disponibles)
            {
                return (disponibles, []);
            }
        }

        var hasta = (int)Math.Min((long)pagina.Saltar + pagina.Tamano, int.MaxValue);
        var colas = new List<(string Tipo, IReadOnlyList<DocumentoPorSeguir> Filas)>();
        var total = 0;
        foreach (var f in fuentes)
        {
            var datos = await f.Fuente.ListarAsync(f.Alcance, filtro, 0, hasta, cancelacion);
            total += datos.Total;
            colas.Add((f.Fuente.Tipo, datos.Elementos));
        }

        var descendente = filtro.Vista == VistaDeSeguimiento.Vencidos;
        var posiciones = new int[colas.Count];
        var mezcla = new List<(string Tipo, DocumentoPorSeguir Documento)>(Math.Min(hasta, total));
        while (mezcla.Count < hasta)
        {
            var mejor = -1;
            for (var k = 0; k < colas.Count; k++)
            {
                if (posiciones[k] >= colas[k].Filas.Count)
                {
                    continue;
                }

                if (mejor < 0 || Antes(colas[k].Filas[posiciones[k]].VigenteHasta, colas[mejor].Filas[posiciones[mejor]].VigenteHasta, descendente))
                {
                    mejor = k;
                }
            }

            if (mejor < 0)
            {
                break;
            }

            mezcla.Add((colas[mejor].Tipo, colas[mejor].Filas[posiciones[mejor]]));
            posiciones[mejor]++;
        }

        return (total, [.. mezcla.Skip(pagina.Saltar)]);
    }

    /// <summary>Como MySQL: sin vigencia va primero al ordenar de menor a mayor y al final de mayor a menor. Empate: no es «antes» (gana la fuente anterior).</summary>
    private static bool Antes(DateOnly? a, DateOnly? b, bool descendente)
    {
        if (a == b)
        {
            return false;
        }

        if (a is null)
        {
            return !descendente;
        }

        if (b is null)
        {
            return descendente;
        }

        return descendente ? a > b : a < b;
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
    IModulosHabilitados habilitados, LimitesDeRecorrido limites)
{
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
        var cumplen = await RecorridoDeTerceros.RecorrerAsync<ClienteSinCompraDto>(clientes, sesion.EmpresaId, new CriteriosDeTer(null, [ReglasDeProspectos.RolCliente], null), limites, async lote =>
        {
            var ultimas = await fuente.UltimasComprasAsync(alcance, [.. lote.Select(t => t.TerceroId)], cancelacion);
            var aceptados = new List<(TerceroDeSegmento, ClienteSinCompraDto)>();
            foreach (var cliente in lote)
            {
                var compro = ultimas.TryGetValue(cliente.TerceroId, out var ultima);
                if (compro && ultima!.Fecha > limite)
                {
                    continue;
                }

                aceptados.Add((cliente, new ClienteSinCompraDto(cliente.TerceroId, cliente.Nombre, compro ? new UltimaCompraDto(ultima!.Folio, ultima.Fecha, ultima.Total, ultima.Moneda) : null)));
            }

            return aceptados;
        }, cancelacion);
        if (!cumplen.EsCorrecto)
        {
            return Resultado.Fallo<ClientesSinCompraDto?>(cumplen.Error!);
        }

        var elementos = cumplen.Valor.Skip(pagina.Saltar).Take(pagina.Tamano).ToList();
        var total = cumplen.Valor.Count;
        return Resultado.Correcto<ClientesSinCompraDto?>(new ClientesSinCompraDto(dias, total, pagina.Pagina, pagina.Tamano, elementos));
    }
}
