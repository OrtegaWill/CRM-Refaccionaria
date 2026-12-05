using System.Text.Json.Serialization;
using Plataforma.Automotriz.Contratos;
using Plataforma.Automotriz.Dominio;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

/// <summary>Una aplicación efectiva de una parte a la configuración en contexto. En la búsqueda trae solo lo que fija el contrato; en «partes por vehículo», también nota y fuente.</summary>
public sealed record AplicacionDeResultadoDto(
    Guid Id, string Posicion, string Lado, bool Revisada,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Nota = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Fuente = null);

public sealed record ViaDeCruceDto(string Numero, string Relacion);

public sealed record SustitutoDeResultadoDto(Guid ConceptoId, string Codigo, string Nombre, string Relacion);

/// <summary>Un renglón de la búsqueda o de «partes por vehículo». Lo opcional se omite, no viaja en <c>null</c> (SPEC-AUT-001 §5.1).</summary>
public sealed record ResultadoDeBusquedaDto(
    Guid ConceptoId, string Codigo, string Nombre, string Estado, string TipoOpcion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Coincidencia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ViaDeCruceDto? Via,
    string Compatibilidad,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AplicacionDeResultadoDto? Aplicacion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<AplicacionDeResultadoDto>? Aplicaciones,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SustitutoDeResultadoDto? Sustituto,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Existencia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Precio,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Marca = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DisponibilidadDto? Disponibilidad = null);

public sealed record AvisoDeBusquedaDto(string Codigo, IReadOnlyList<Guid> TipoParteIds);

public sealed record SugerenciaDeBusquedaDto(string Tipo);

public sealed record RespuestaDeBusquedaDto(
    IReadOnlyList<ResultadoDeBusquedaDto> Datos, int Pagina, int Tamano, int Total, IReadOnlyList<AvisoDeBusquedaDto> Avisos, IReadOnlyList<SugerenciaDeBusquedaDto> Sugerencias,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ListaDePrecioResumen? Lista = null);

public sealed record FiltroDeBusqueda(string? Q, Guid? ConfiguracionId, Guid? TipoParteId, Guid? ListaPrecioId, bool Amplia, Guid? MarcaId = null);

/// <summary>
/// Existencia disponible de la sucursal de la sesión, sumada en sus almacenes vendibles (DEC-130 punto 1). Nulo si no se conoce: sin permiso, sin INV o INV
/// deshabilitado. Un concepto sin saldo es 0.
/// </summary>
public interface IExistenciaDeSucursal
{
    Task<IReadOnlyDictionary<Guid, decimal>?> DisponibleAsync(IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion);
}

/// <summary>
/// Lo disponible lo pide a <see cref="IExistencias.DisponibleVendibleAsync"/> de INV (una consulta para todos los conceptos). Sin permiso, sin INV o con INV
/// deshabilitado para la empresa devuelve nulo: el campo se omite y la búsqueda responde (columna «Si falta» de la matriz de arquitectura-modular).
/// </summary>
public sealed class ExistenciaDeSucursal(IPermisos permisos, IIntegracionOpcional<IExistencias> inventario) : IExistenciaDeSucursal
{
    public async Task<IReadOnlyDictionary<Guid, decimal>?> DisponibleAsync(IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
    {
        if (!await permisos.TieneAsync(PermisosDeLectura.ExistenciaConsultar, cancelacion) || await inventario.ObtenerAsync(cancelacion) is not { } existencias)
        {
            return null;
        }

        // Una existencia negativa (BR-INV-006) se muestra como 0 y cuenta como no disponible, en el orden y en BR-AUT-006.
        var disponible = await existencias.DisponibleVendibleAsync(conceptoIds, cancelacion);
        return disponible.ToDictionary(p => p.Key, p => Math.Max(0m, p.Value));
    }
}

public static class PermisosDeLectura
{
    public const string PrecioConsultar = "cat.precio.consultar";
    public const string ExistenciaConsultar = "inv.existencia.consultar";
}

/// <summary>
/// Búsqueda de mostrador y partes por vehículo (SPEC-AUT-001 §5.1; FR-AUT-008; BR-AUT-001 a 004; DEC-127). La compatibilidad sale solo de la tabla de aplicaciones
/// efectivas, nunca del texto de una descripción. El precio solo viaja con <c>cat.precio.consultar</c> y una lista; la existencia, con permiso e INV. Sin ninguno
/// de los dos la búsqueda responde igual.
/// </summary>
public sealed class BuscarPartes(
    ComandosSql sql, ConsultaDeNumeros numeros, ConsultarVehiculos vehiculos, IConceptos conceptos, IPrecios precios, IListasPrecio listas,
    IExistenciaDeSucursal existencia, IPermisos permisos, IReloj reloj)
{
    private const int NivelCodigoInterno = 1;
    private const int NivelCodigoSecundario = 3;
    private const int NivelAlterno = 4;
    private const int NivelParte = 5;
    private const int NivelCruzada = 6;
    private const int NivelTexto = 7;
    private const int PrefijoMinimo = 4;

    private sealed class Candidato(Guid id, int nivel, string fuente, ViaDeCruceDto? via)
    {
        public Guid Id { get; } = id;

        public int Nivel { get; set; } = nivel;

        public string Fuente { get; set; } = fuente;

        public ViaDeCruceDto? Via { get; set; } = via;

        public List<AplicacionDeResultadoDto> Aplicaciones { get; } = [];

        public string? TipoOpcion { get; set; }
    }

    private sealed record ConfiguracionDeBusqueda(Guid Id, Guid ModeloId, int Anio, string Region, string? Motor);

    public async Task<Resultado<RespuestaDeBusquedaDto>> BuscarAsync(SesionActual sesion, FiltroDeBusqueda filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        var q = filtro.Q?.Trim();
        if (string.IsNullOrEmpty(q) && filtro.ConfiguracionId is null)
        {
            return Resultado.Fallo<RespuestaDeBusquedaDto>(new ErrorRegla(ErroresAutomotriz.BusquedaSinCriterio, "Se exige q o configuracionId (SPEC-AUT-001 §5.1)."));
        }

        if (string.IsNullOrEmpty(q))
        {
            return await PartesDeConfiguracionAsync(sesion, filtro.ConfiguracionId!.Value, filtro.TipoParteId, filtro.ListaPrecioId, pagina, cancelacion, filtro.MarcaId);
        }

        var invalido = await ValidarAsync(sesion, filtro.ConfiguracionId, filtro.TipoParteId, cancelacion);
        if (invalido.error is not null)
        {
            return Resultado.Fallo<RespuestaDeBusquedaDto>(invalido.error);
        }

        var candidatos = new Dictionary<Guid, Candidato>();
        var directos = new HashSet<Guid>();
        var sustitutos = new HashSet<Guid>();

        void Agregar(Guid id, int nivel, string fuente, ViaDeCruceDto? via = null)
        {
            if (!candidatos.TryGetValue(id, out var actual))
            {
                candidatos[id] = new Candidato(id, nivel, fuente, via);
            }
            else if (nivel < actual.Nivel)
            {
                actual.Nivel = nivel;
                actual.Fuente = fuente;
                actual.Via = via;
            }
        }

        if (await conceptos.BuscarPorCodigoAsync(sesion.EmpresaId, q, cancelacion) is { } porCodigo)
        {
            var interno = string.Equals(porCodigo.Codigo, q, StringComparison.Ordinal);
            Agregar(porCodigo.Id, interno ? NivelCodigoInterno : NivelCodigoSecundario, interno ? "codigoInterno" : "codigoSecundario");
        }

        var variantes = NormalizadorNumeroParte.Variantes(q, await vehiculos.ReglasAsync(sesion.EmpresaId, cancelacion));
        if (variantes.Count > 0)
        {
            foreach (var h in await numeros.ConceptosAsync(sesion.EmpresaId, variantes, prefijo: false, cancelacion))
            {
                _ = directos.Add(h.ConceptoId);
                Agregar(h.ConceptoId, h.Fuente == "numeroAlterno" ? NivelAlterno : NivelParte, h.Fuente);
            }

            var cruces = await numeros.CrucesAsync(sesion.EmpresaId, variantes, cancelacion);
            foreach (var h in await numeros.ConceptosAsync(sesion.EmpresaId, [.. cruces.Select(c => c.NumeroHalladoNormalizado).Distinct(StringComparer.Ordinal)], prefijo: false, cancelacion))
            {
                foreach (var c in cruces.Where(c => c.NumeroHalladoNormalizado == h.NumeroNormalizado))
                {
                    Agregar(h.ConceptoId, NivelCruzada, "referenciaCruzada", new ViaDeCruceDto(h.Numero, c.Relacion));
                    if (c.Relacion == RelacionesDeCruce.SustituyeA)
                    {
                        _ = sustitutos.Add(h.ConceptoId);
                    }
                }
            }

            if (candidatos.Count == 0 && filtro.Amplia && variantes.Any(v => v.Length >= PrefijoMinimo))
            {
                foreach (var h in await numeros.ConceptosAsync(sesion.EmpresaId, [.. variantes.Where(v => v.Length >= PrefijoMinimo)], prefijo: true, cancelacion))
                {
                    Agregar(h.ConceptoId, h.Fuente == "numeroAlterno" ? NivelAlterno : NivelParte, h.Fuente);
                }
            }
        }

        // Por texto (SPEC-AUT-001 §5.1): nombre y descripción por el índice de texto completo de CAT; y, como hasta ahora, el fragmento de código o de nombre.
        foreach (var id in await conceptos.BuscarIdsPorTextoAsync(sesion.EmpresaId, q, ConsultaDeNumeros.Tope, cancelacion))
        {
            Agregar(id, NivelTexto, "texto");
        }

        foreach (var id in await conceptos.BuscarIdsAsync(sesion.EmpresaId, q, null, ConsultaDeNumeros.Tope, cancelacion))
        {
            Agregar(id, NivelTexto, "texto");
        }

        foreach (var id in await numeros.ConceptosPorSinonimoAsync(sesion.EmpresaId, q, cancelacion))
        {
            Agregar(id, NivelTexto, "texto");
        }

        var avisos = invalido.configuracion is { Motor: null } cfg && filtro.TipoParteId is null ? await AvisosDeMotorAsync(sesion.EmpresaId, cfg, cancelacion) : [];
        return await ArmarAsync(sesion, [.. candidatos.Values], directos, sustitutos, filtro.ConfiguracionId, filtro.TipoParteId, filtro.ListaPrecioId, pagina, avisos, cancelacion, filtro.MarcaId);
    }

    /// <summary>
    /// BR-AUT-002: con una configuración sin motor, los tipos que dependen del motor y tienen aplicaciones a ese modelo, año y región (con cualquier motor o, si llegaron
    /// así, a la propia configuración): no se ofrecen hasta elegir el motor.
    /// </summary>
    private async Task<List<AvisoDeBusquedaDto>> AvisosDeMotorAsync(Guid empresaId, ConfiguracionDeBusqueda cfg, CancellationToken cancelacion)
    {
        var tipos = await sql.ListarAsync(
            $"SELECT DISTINCT a.tipo_parte_id FROM aut_configuracion h JOIN aut_aplicacion a ON a.configuracion_id = h.id {SqlDeAutomotriz.UnirVersionActiva("a", "va")} "
            + "JOIN aut_tipo_parte tp ON tp.id = a.tipo_parte_id AND tp.depende_de_motor = 1 "
            + $"WHERE h.modelo_id = @m AND h.anio = @a AND h.region = @r AND {SqlDeAutomotriz.Visible("h")} AND {SqlDeAutomotriz.Visible("a")} AND {SqlDeAutomotriz.Efectiva("a", "va")} ORDER BY a.tipo_parte_id",
            l => l.GetGuid(0), cancelacion, ("@e", empresaId), ("@m", cfg.ModeloId), ("@a", cfg.Anio), ("@r", cfg.Region));
        return tipos.Count > 0 ? [new AvisoDeBusquedaDto("aut.motor_requerido", tipos)] : [];
    }

    /// <summary>Conceptos con aplicación efectiva a la configuración (BR-AUT-001), con la exigencia de motor de BR-AUT-002.</summary>
    public async Task<Resultado<RespuestaDeBusquedaDto>> PartesDeConfiguracionAsync(
        SesionActual sesion, Guid configuracionId, Guid? tipoParteId, Guid? listaPrecioId, ParametrosDePagina pagina, CancellationToken cancelacion, Guid? marcaId = null)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var invalido = await ValidarAsync(sesion, configuracionId, tipoParteId, cancelacion);
        if (invalido.error is not null)
        {
            return Resultado.Fallo<RespuestaDeBusquedaDto>(invalido.error);
        }

        var cfg = invalido.configuracion!;
        var sinMotor = cfg.Motor is null && tipoParteId is null;
        var filas = await sql.ListarAsync(
            $"SELECT v.concepto_id, v.tipo_opcion, a.id, a.posicion, a.lado, a.nota, a.fuente, a.revisada FROM aut_aplicacion a {SqlDeAutomotriz.UnirVersionActiva("a", "va")} "
            + "JOIN aut_vinculo_concepto v ON v.parte_referencia_id = a.parte_referencia_id AND v.empresa_id = @e AND v.activo = 1 "
            + $"{(sinMotor ? "JOIN aut_tipo_parte tp ON tp.id = a.tipo_parte_id AND tp.depende_de_motor = 0 " : string.Empty)}"
            + $"WHERE a.configuracion_id = @c AND {SqlDeAutomotriz.Visible("a")} AND {SqlDeAutomotriz.Efectiva("a", "va")} AND (@t IS NULL OR a.tipo_parte_id = @t) ORDER BY v.concepto_id, a.id",
            l => (Concepto: l.GetGuid(0), Opcion: l.GetString(1), App: new AplicacionDeResultadoDto(l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetBoolean(7), Lectura.TextoONulo(l, 5), l.GetString(6))),
            cancelacion, ("@e", sesion.EmpresaId), ("@c", configuracionId), ("@t", tipoParteId));
        var candidatos = new Dictionary<Guid, Candidato>();
        foreach (var (concepto, opcion, app) in filas)
        {
            if (!candidatos.TryGetValue(concepto, out var c))
            {
                candidatos[concepto] = c = new Candidato(concepto, 0, "aplicacion", null);
            }

            c.TipoOpcion = c.TipoOpcion is null || OrdenDeOpciones.RangoDeOpcion(opcion) < OrdenDeOpciones.RangoDeOpcion(c.TipoOpcion) ? opcion : c.TipoOpcion;
            if (c.Aplicaciones.TrueForAll(a => a.Id != app.Id))
            {
                c.Aplicaciones.Add(app);
            }
        }

        var avisos = sinMotor ? await AvisosDeMotorAsync(sesion.EmpresaId, cfg, cancelacion) : [];
        return await ArmarAsync(sesion, [.. candidatos.Values], [], [], configuracionId, tipoParteId, listaPrecioId, pagina, avisos, cancelacion, marcaId);
    }

    private async Task<(ErrorRegla? error, ConfiguracionDeBusqueda? configuracion)> ValidarAsync(SesionActual sesion, Guid? configuracionId, Guid? tipoParteId, CancellationToken cancelacion)
    {
        ConfiguracionDeBusqueda? cfg = null;
        if (configuracionId is { } id)
        {
            cfg = await sql.PrimeroAsync(
                $"SELECT c.id, c.modelo_id, c.anio, c.region, c.motor FROM aut_configuracion c WHERE c.id = @i AND {SqlDeAutomotriz.Visible("c")}",
                l => new ConfiguracionDeBusqueda(l.GetGuid(0), l.GetGuid(1), l.GetInt32(2), l.GetString(3), Lectura.TextoONulo(l, 4)), cancelacion, ("@i", id), ("@e", sesion.EmpresaId));
            if (cfg is null)
            {
                return (ErroresAutomotriz.NoExiste("Configuración"), null);
            }
        }

        if (tipoParteId is { } tipo)
        {
            var dependeFilas = await sql.ListarAsync(
                $"SELECT t.depende_de_motor FROM aut_tipo_parte t WHERE t.id = @i AND {SqlDeAutomotriz.Visible("t")}", l => l.GetBoolean(0), cancelacion, ("@i", tipo), ("@e", sesion.EmpresaId));
            if (dependeFilas.Count == 0)
            {
                return (new ErrorRegla(ErroresDeCompatibilidad.TipoParteNoValido, "El tipo de parte no existe o no es de la empresa."), null);
            }

            // BR-AUT-002: una parte que depende del motor no se ofrece para una configuración sin motor; se ofrecen los motores que sí existen para ese modelo y año.
            if (dependeFilas[0] && cfg is { Motor: null } && configuracionId is not null)
            {
                var motores = await sql.ListarAsync(
                    $"SELECT c.id, c.motor FROM aut_configuracion c WHERE c.modelo_id = @m AND c.anio = @a AND c.region = @r AND c.motor IS NOT NULL AND {SqlDeAutomotriz.Visible("c")} ORDER BY c.motor_clave, c.id",
                    l => new MotorDisponible(l.GetGuid(0), l.GetString(1)), cancelacion, ("@m", cfg.ModeloId), ("@a", cfg.Anio), ("@r", cfg.Region), ("@e", sesion.EmpresaId));
                return (ErroresAutomotriz.MotorRequerido(motores), null);
            }
        }

        return (null, cfg);
    }

    private async Task<Resultado<RespuestaDeBusquedaDto>> ArmarAsync(
        SesionActual sesion, List<Candidato> candidatos, HashSet<Guid> directos, HashSet<Guid> sustitutos, Guid? configuracionId, Guid? tipoParteId, Guid? listaPrecioId,
        ParametrosDePagina pagina, List<AvisoDeBusquedaDto> avisos, CancellationToken cancelacion, Guid? marcaId = null)
    {
        var verPrecio = listaPrecioId is not null && await permisos.TieneAsync(PermisosDeLectura.PrecioConsultar, cancelacion);
        ListaDePrecioResumen? lista = null;
        if (verPrecio)
        {
            lista = await listas.ObtenerActivaAsync(sesion.EmpresaId, listaPrecioId!.Value, cancelacion);
            if (lista is null)
            {
                return Resultado.Fallo<RespuestaDeBusquedaDto>(ErroresAutomotriz.DatoInvalido("listaPrecioId", "La lista de precios no existe o no está activa."));
            }
        }

        // Los conceptos inactivos no se ofrecen; una pieza sustituida ofrece también a su sustituto (DEC-127 punto 8).
        var info = new Dictionary<Guid, ConceptoResumen>(await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. candidatos.Select(c => c.Id)], cancelacion));
        foreach (var c in info.Values.Where(c => c.Estado == "sustituido" && c.SustitutoId is not null).ToList())
        {
            if (candidatos.TrueForAll(x => x.Id != c.SustitutoId!.Value))
            {
                candidatos.Add(new Candidato(c.SustitutoId!.Value, NivelCruzada, "sustituto", null));
            }
        }

        foreach (var (id, resumen) in await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. candidatos.Select(c => c.Id).Where(id => !info.ContainsKey(id))], cancelacion))
        {
            info[id] = resumen;
        }

        candidatos = [.. candidatos.Where(c => info.TryGetValue(c.Id, out var r) && r.Estado != "inactivo" && (marcaId is null || r.MarcaId == marcaId))];

        var ids = candidatos.Select(c => c.Id).ToList();
        var tipos = new Dictionary<Guid, string>();
        var conTipoPedido = new HashSet<Guid>();
        foreach (var (concepto, opcion, parteTipo) in await VinculosAsync(sesion.EmpresaId, ids, cancelacion))
        {
            tipos[concepto] = tipos.TryGetValue(concepto, out var actual) && OrdenDeOpciones.RangoDeOpcion(actual) <= OrdenDeOpciones.RangoDeOpcion(opcion) ? actual : opcion;
            if (tipoParteId is { } pedido && parteTipo == pedido)
            {
                _ = conTipoPedido.Add(concepto);
            }
        }

        if (tipoParteId is not null)
        {
            candidatos = [.. candidatos.Where(c => c.Aplicaciones.Count > 0 || conTipoPedido.Contains(c.Id))];
        }

        var compatibilidad = configuracionId is { } cfg
            ? await CompatibilidadAsync(sesion.EmpresaId, cfg, candidatos.Where(c => c.Aplicaciones.Count == 0).Select(c => c.Id).ToList(), cancelacion)
            : null;
        if (compatibilidad is not null)
        {
            foreach (var c in candidatos.Where(c => c.Aplicaciones.Count == 0 && compatibilidad.TryGetValue(c.Id, out _)))
            {
                c.Aplicaciones.AddRange(compatibilidad[c.Id]);
            }
        }

        var disponible = await existencia.DisponibleAsync(ids, cancelacion);

        string Compat(Candidato c) => configuracionId is null ? "sinVehiculo" : c.Aplicaciones.Count == 0 ? "sinAplicacion" : c.Aplicaciones.Exists(a => a.Revisada) ? "aplica" : "verificar";

        bool? ConExistencia(Candidato c) =>
            disponible is null ? null : !info[c.Id].ManejaExistencias || disponible.GetValueOrDefault(c.Id) > 0;

        var ordenados = candidatos
            .Select(c => (Candidato: c, Clave: new ClaveDeOrden(configuracionId is null ? null : Compat(c), ConExistencia(c), c.Nivel, c.TipoOpcion ?? tipos.GetValueOrDefault(c.Id, "generica"), info[c.Id].Codigo, c.Id)))
            .OrderBy(x => x.Clave, OrdenDeOpciones.Instancia).ToList();

        var sustitutoDe = SustitutoPorConcepto(info, directos, sustitutos);
        var ahora = reloj.Ahora;
        var pagina1 = new List<ResultadoDeBusquedaDto>();
        foreach (var (c, _) in ordenados.Skip(pagina.Saltar).Take(pagina.Tamano))
        {
            var r = info[c.Id];
            var stock = disponible is null || !r.ManejaExistencias ? (decimal?)null : disponible.GetValueOrDefault(c.Id);
            decimal? precio = null;
            if (verPrecio && (stock is null || stock > 0) && await precios.VigenteAsync(sesion.EmpresaId, c.Id, listaPrecioId!.Value, ahora, cancelacion) is { } p)
            {
                precio = Math.Round(p.Importe, 2, MidpointRounding.AwayFromZero);
            }

            var sustituto = sustitutoDe(c.Id);
            var compat = Compat(c);
            pagina1.Add(new ResultadoDeBusquedaDto(
                c.Id, r.Codigo, r.Nombre, r.Estado, c.TipoOpcion ?? tipos.GetValueOrDefault(c.Id, "generica"),
                configuracionId is not null && c.Nivel == 0 ? null : c.Fuente, c.Via, compat,
                configuracionId is not null && c.Nivel != 0 ? c.Aplicaciones.Select(a => a with { Nota = null, Fuente = null }).FirstOrDefault() : null,
                configuracionId is not null && c.Nivel == 0 ? c.Aplicaciones : null, sustituto, stock, precio, r.MarcaNombre, DisponibilidadDeConcepto(disponible, r, c.Id)));
        }

        var sugerencias = ordenados.Count == 0 ? new List<SugerenciaDeBusquedaDto> { new("navegarPorVehiculo"), new("busquedaAmplia") } : [];
        return Resultado.Correcto(new RespuestaDeBusquedaDto(pagina1, pagina.Pagina, pagina.Tamano, ordenados.Count, avisos, sugerencias, lista));
    }

    private static DisponibilidadDto? DisponibilidadDeConcepto(IReadOnlyDictionary<Guid, decimal>? disponible, ConceptoResumen r, Guid id)
    {
        if (disponible is null)
        {
            return null;
        }

        if (!r.ManejaExistencias)
        {
            return new DisponibilidadDto("noManejaExistencias", null);
        }

        var propia = disponible.GetValueOrDefault(id);
        return new DisponibilidadDto(propia > 0 ? "disponible" : "agotado", propia);
    }

    /// <summary>El sustituto de un concepto reemplazado: el que dice su propio estado en CAT o, si no, el que una sustitución direccional dejó entre los hallados (BR-AUT-004).</summary>
    private static Func<Guid, SustitutoDeResultadoDto?> SustitutoPorConcepto(Dictionary<Guid, ConceptoResumen> info, HashSet<Guid> directos, HashSet<Guid> sustitutos)
    {
        // Un concepto inactivo tampoco se ofrece como sustituto (DEC-127 punto 8; BR-CAT-004).
        var porCruce = sustitutos.Where(info.ContainsKey).Select(id => info[id]).Where(r => r.Estado != "inactivo").OrderBy(r => r.Codigo, StringComparer.Ordinal).FirstOrDefault();
        return id =>
        {
            if (info.TryGetValue(id, out var r) && r.Estado == "sustituido" && r.SustitutoId is { } s && info.TryGetValue(s, out var destino) && destino.Estado != "inactivo")
            {
                return new SustitutoDeResultadoDto(destino.Id, destino.Codigo, destino.Nombre, "sustituidoPor");
            }

            return directos.Contains(id) && porCruce is not null && porCruce.Id != id ? new SustitutoDeResultadoDto(porCruce.Id, porCruce.Codigo, porCruce.Nombre, "sustituidoPor") : null;
        };
    }

    private async Task<IReadOnlyList<(Guid Concepto, string Opcion, Guid TipoParte)>> VinculosAsync(Guid empresaId, IReadOnlyList<Guid> ids, CancellationToken cancelacion)
    {
        var filas = new List<(Guid, string, Guid)>();
        foreach (var lote in ids.Chunk(500))
        {
            filas.AddRange(await sql.ListarAsync(
                "SELECT v.concepto_id, v.tipo_opcion, p.tipo_parte_id FROM aut_vinculo_concepto v JOIN aut_parte_referencia p ON p.id = v.parte_referencia_id "
                + $"WHERE v.empresa_id = @e AND v.activo = 1 AND v.concepto_id IN ({string.Join(", ", lote.Select((_, i) => $"@c{i}"))})",
                l => (l.GetGuid(0), l.GetString(1), l.GetGuid(2)), cancelacion, [("@e", empresaId), .. lote.Select((c, i) => ($"@c{i}", (object?)c))]));
        }

        return filas;
    }

    /// <summary>Las aplicaciones efectivas de los conceptos a la configuración (BR-AUT-001): por la parte vinculada, nunca por el texto del concepto.</summary>
    private async Task<Dictionary<Guid, List<AplicacionDeResultadoDto>>> CompatibilidadAsync(Guid empresaId, Guid configuracionId, IReadOnlyList<Guid> ids, CancellationToken cancelacion)
    {
        var resultado = new Dictionary<Guid, List<AplicacionDeResultadoDto>>();
        foreach (var lote in ids.Chunk(500))
        {
            var filas = await sql.ListarAsync(
                $"SELECT v.concepto_id, a.id, a.posicion, a.lado, a.revisada FROM aut_vinculo_concepto v JOIN aut_aplicacion a ON a.parte_referencia_id = v.parte_referencia_id AND a.configuracion_id = @c {SqlDeAutomotriz.UnirVersionActiva("a", "va")} "
                + $"WHERE v.empresa_id = @e AND v.activo = 1 AND v.concepto_id IN ({string.Join(", ", lote.Select((_, i) => $"@i{i}"))}) AND {SqlDeAutomotriz.Visible("a")} AND {SqlDeAutomotriz.Efectiva("a", "va")} ORDER BY a.id",
                l => (Concepto: l.GetGuid(0), App: new AplicacionDeResultadoDto(l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetBoolean(4))),
                cancelacion, [("@e", empresaId), ("@c", configuracionId), .. lote.Select((c, i) => ($"@i{i}", (object?)c))]);
            foreach (var (concepto, app) in filas)
            {
                if (!resultado.TryGetValue(concepto, out var lista))
                {
                    resultado[concepto] = lista = [];
                }

                if (lista.TrueForAll(a => a.Id != app.Id))
                {
                    lista.Add(app);
                }
            }
        }

        return resultado;
    }
}
