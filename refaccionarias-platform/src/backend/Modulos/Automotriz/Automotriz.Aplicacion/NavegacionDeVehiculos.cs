using Plataforma.Automotriz.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

public sealed record MarcaDeVehiculoDto(Guid Id, string Clave, string Nombre, string Origen);

public sealed record ModeloDeVehiculoDto(Guid Id, Guid MarcaId, string Nombre, string Origen);

public sealed record ConfiguracionDto(Guid Id, Guid ModeloId, int Anio, string? Motor, string Region, string Origen);

public sealed record TipoDeParteDto(Guid Id, string Clave, string Nombre, string Nivel, Guid? PadreId, bool DependeDeMotor);

public sealed record ParteDeReferenciaDto(Guid Id, string Numero, string NumeroNormalizado, string? Descripcion, Guid TipoParteId, string? MarcaParte, string Origen);

/// <summary>
/// Navegación por vehículo y partes de referencia, solo lectura (SPEC-AUT-001 §5.1, «Navegación por vehículo»; FR-AUT-009). Toda consulta filtra la empresa de la
/// sesión y deja ver lo de la plataforma. Solo se ofrecen configuraciones que existen: no se inventa un motor para un modelo y año (BR-AUT-002).
/// </summary>
public sealed class ConsultarVehiculos(ComandosSql sql)
{
    private const string Region = "MX";

    public async Task<PaginaDeDatos<MarcaDeVehiculoDto>> MarcasAsync(SesionActual sesion, string? q, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var patron = string.IsNullOrWhiteSpace(q) ? null : "%" + Utiles.EscaparLike(q.Trim()) + "%";
        var filtro = $" FROM aut_marca_vehiculo m WHERE {SqlDeAutomotriz.Visible("m")} AND (@q IS NULL OR m.nombre LIKE @q)";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@q", patron) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + filtro, cancelacion, p);
        var datos = await sql.ListarAsync(
            "SELECT m.id, m.clave, m.nombre, m.empresa_id" + filtro + " ORDER BY m.nombre, m.id LIMIT @t OFFSET @s",
            l => new MarcaDeVehiculoDto(l.GetGuid(0), l.GetString(1), l.GetString(2), Utiles.OrigenDe(Lectura.GuidONulo(l, 3))), cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return new PaginaDeDatos<MarcaDeVehiculoDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<Resultado<PaginaDeDatos<ModeloDeVehiculoDto>>> ModelosAsync(SesionActual sesion, Guid? marcaId, string? q, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (marcaId is not { } marca)
        {
            return Resultado.Fallo<PaginaDeDatos<ModeloDeVehiculoDto>>(ErroresAutomotriz.DatoInvalido("marcaId", "Es obligatorio."));
        }

        if (await sql.ContarAsync($"SELECT COUNT(*) FROM aut_marca_vehiculo m WHERE m.id = @i AND {SqlDeAutomotriz.Visible("m")}", cancelacion, ("@i", marca), ("@e", sesion.EmpresaId)) == 0)
        {
            return Resultado.Fallo<PaginaDeDatos<ModeloDeVehiculoDto>>(ErroresAutomotriz.NoExiste("Marca de vehículo"));
        }

        var patron = string.IsNullOrWhiteSpace(q) ? null : "%" + Utiles.EscaparLike(q.Trim()) + "%";
        var filtro = $" FROM aut_modelo_vehiculo m WHERE m.marca_id = @m AND {SqlDeAutomotriz.Visible("m")} AND (@q IS NULL OR m.nombre LIKE @q)";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@m", marca), ("@q", patron) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + filtro, cancelacion, p);
        var datos = await sql.ListarAsync(
            "SELECT m.id, m.marca_id, m.nombre, m.empresa_id" + filtro + " ORDER BY m.nombre, m.id LIMIT @t OFFSET @s",
            l => new ModeloDeVehiculoDto(l.GetGuid(0), l.GetGuid(1), l.GetString(2), Utiles.OrigenDe(Lectura.GuidONulo(l, 3))), cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<ModeloDeVehiculoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<PaginaDeDatos<ConfiguracionDto>>> ConfiguracionesAsync(
        SesionActual sesion, Guid? modeloId, int? anio, string? region, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (modeloId is not { } modelo)
        {
            return Resultado.Fallo<PaginaDeDatos<ConfiguracionDto>>(ErroresAutomotriz.DatoInvalido("modeloId", "Es obligatorio."));
        }

        if (await sql.ContarAsync($"SELECT COUNT(*) FROM aut_modelo_vehiculo m WHERE m.id = @i AND {SqlDeAutomotriz.Visible("m")}", cancelacion, ("@i", modelo), ("@e", sesion.EmpresaId)) == 0)
        {
            return Resultado.Fallo<PaginaDeDatos<ConfiguracionDto>>(ErroresAutomotriz.NoExiste("Modelo de vehículo"));
        }

        var filtro = $" FROM aut_configuracion c WHERE c.modelo_id = @m AND {SqlDeAutomotriz.Visible("c")} AND (@a IS NULL OR c.anio = @a) AND c.region = @r";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@m", modelo), ("@a", anio), ("@r", string.IsNullOrWhiteSpace(region) ? Region : region.Trim()) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + filtro, cancelacion, p);
        var datos = await sql.ListarAsync(
            "SELECT c.id, c.modelo_id, c.anio, c.motor, c.region, c.empresa_id" + filtro + " ORDER BY c.anio, c.motor_clave, c.id LIMIT @t OFFSET @s",
            l => new ConfiguracionDto(l.GetGuid(0), l.GetGuid(1), l.GetInt32(2), Lectura.TextoONulo(l, 3), l.GetString(4), Utiles.OrigenDe(Lectura.GuidONulo(l, 5))), cancelacion,
            [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<ConfiguracionDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    /// <summary>
    /// Categorías, grupos y tipos. Con <paramref name="configuracionId"/> solo los que tienen alguna aplicación efectiva a esa configuración, y los
    /// ancestros de esos tipos para que la jerarquía se pueda recorrer.
    /// </summary>
    public async Task<Resultado<PaginaDeDatos<TipoDeParteDto>>> TiposDeParteAsync(
        SesionActual sesion, Guid? padreId, Guid? configuracionId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (padreId is { } padre && await sql.ContarAsync($"SELECT COUNT(*) FROM aut_tipo_parte t WHERE t.id = @i AND {SqlDeAutomotriz.Visible("t")}", cancelacion, ("@i", padre), ("@e", sesion.EmpresaId)) == 0)
        {
            return Resultado.Fallo<PaginaDeDatos<TipoDeParteDto>>(ErroresAutomotriz.NoExiste("Tipo de parte"));
        }

        if (configuracionId is { } cfg && await sql.ContarAsync($"SELECT COUNT(*) FROM aut_configuracion c WHERE c.id = @i AND {SqlDeAutomotriz.Visible("c")}", cancelacion, ("@i", cfg), ("@e", sesion.EmpresaId)) == 0)
        {
            return Resultado.Fallo<PaginaDeDatos<TipoDeParteDto>>(ErroresAutomotriz.NoExiste("Configuración"));
        }

        var con = configuracionId is null
            ? string.Empty
            : $"WITH RECURSIVE aplicables (id) AS (SELECT DISTINCT a.tipo_parte_id FROM aut_aplicacion a {SqlDeAutomotriz.UnirVersionActiva("a", "va")} WHERE a.configuracion_id = @c AND {SqlDeAutomotriz.Visible("a")} AND {SqlDeAutomotriz.Efectiva("a", "va")} UNION SELECT t2.padre_id FROM aut_tipo_parte t2 JOIN aplicables ap ON ap.id = t2.id WHERE t2.padre_id IS NOT NULL) ";
        var union = configuracionId is null ? string.Empty : " AND t.id IN (SELECT id FROM aplicables)";
        var filtro = $" FROM aut_tipo_parte t WHERE {SqlDeAutomotriz.Visible("t")} AND (@p IS NULL OR t.padre_id = @p){union}";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@p", padreId), ("@c", configuracionId) };
        var total = (int)await sql.ContarAsync(con + "SELECT COUNT(*)" + filtro, cancelacion, p);
        var datos = await sql.ListarAsync(
            con + "SELECT t.id, t.clave, t.nombre, t.nivel, t.padre_id, t.depende_de_motor" + filtro + " ORDER BY t.nombre, t.id LIMIT @t2 OFFSET @s",
            l => new TipoDeParteDto(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), Lectura.GuidONulo(l, 4), l.GetBoolean(5)), cancelacion,
            [.. p, ("@t2", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<TipoDeParteDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    /// <summary>
    /// Partes de referencia. <paramref name="q"/> se normaliza con <see cref="NormalizadorNumeroParte"/> y las variantes de las reglas de marca (BR-AUT-003) y busca
    /// por prefijo del número normalizado; si no deja ningún carácter, busca por descripción.
    /// </summary>
    public async Task<Resultado<PaginaDeDatos<ParteDeReferenciaDto>>> PartesAsync(
        SesionActual sesion, string? q, Guid? tipoParteId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (tipoParteId is { } tipo && await sql.ContarAsync($"SELECT COUNT(*) FROM aut_tipo_parte t WHERE t.id = @i AND {SqlDeAutomotriz.Visible("t")}", cancelacion, ("@i", tipo), ("@e", sesion.EmpresaId)) == 0)
        {
            return Resultado.Fallo<PaginaDeDatos<ParteDeReferenciaDto>>(ErroresAutomotriz.NoExiste("Tipo de parte"));
        }

        var criterio = string.Empty;
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@tp", tipoParteId) };
        if (!string.IsNullOrWhiteSpace(q))
        {
            var reglas = await ReglasAsync(sesion.EmpresaId, cancelacion);
            var variantes = NormalizadorNumeroParte.Variantes(q, reglas);
            if (variantes.Count > 0)
            {
                criterio = " AND (" + string.Join(" OR ", variantes.Select((_, i) => $"p.numero_normalizado LIKE @v{i}")) + ")";
                parametros.AddRange(variantes.Select((v, i) => ($"@v{i}", (object?)(Utiles.EscaparLike(v) + "%"))));
            }
            else
            {
                criterio = " AND p.descripcion LIKE @d";
                parametros.Add(("@d", "%" + Utiles.EscaparLike(q.Trim()) + "%"));
            }
        }

        var filtro = $" FROM aut_parte_referencia p WHERE {SqlDeAutomotriz.Visible("p")} AND (@tp IS NULL OR p.tipo_parte_id = @tp){criterio}";
        var p2 = parametros.ToArray();
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + filtro, cancelacion, p2);
        var datos = await sql.ListarAsync(
            "SELECT p.id, p.numero, p.numero_normalizado, p.descripcion, p.tipo_parte_id, p.marca_parte, p.empresa_id" + filtro + " ORDER BY p.numero_normalizado, p.marca_parte_clave, p.id LIMIT @t OFFSET @s",
            l => new ParteDeReferenciaDto(l.GetGuid(0), l.GetString(1), l.GetString(2), Lectura.TextoONulo(l, 3), l.GetGuid(4), Lectura.TextoONulo(l, 5), Utiles.OrigenDe(Lectura.GuidONulo(l, 6))), cancelacion,
            [.. p2, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<ParteDeReferenciaDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    /// <summary>Las reglas de normalización vigentes para la empresa (las suyas y las de la plataforma). Vacío mientras el cliente no dicte ninguna.</summary>
    public async Task<IReadOnlyList<ReglaDeMarca>> ReglasAsync(Guid empresaId, CancellationToken cancelacion) =>
        await sql.ListarAsync(
            $"SELECT r.marca_parte, r.tipo_regla FROM aut_regla_normalizacion r WHERE {SqlDeAutomotriz.Visible("r")} AND r.activa = 1 ORDER BY r.marca_parte, r.id",
            l => new ReglaDeMarca(l.GetString(0), l.GetString(1) == "quitarCerosIzquierda"), cancelacion, ("@e", empresaId));
}
