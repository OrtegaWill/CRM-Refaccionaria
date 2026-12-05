using System.Text.Json.Serialization;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

public sealed record ElementoDeCatalogoDto(
    Guid Id, string Clave, string Descripcion, bool Activo, int Version, string? Tipo, string? Nivel, Guid? PadreId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? RequiereReferencia = null);

/// <summary>Cuerpo del alta y de la edición: <c>{ clave, descripcion, activo, version }</c>, más <c>tipo</c> (motivos; en formas de pago <c>efectivo</c>, <c>electronico</c> u <c>otro</c>), <c>requiereReferencia</c> (formas de pago) o <c>nivel</c> y <c>padreId</c> (divisiones).</summary>
public sealed record CuerpoDeCatalogo(string? Clave, string? Descripcion, bool? Activo, int? Version, string? Tipo, string? Nivel, Guid? PadreId, bool? RequiereReferencia = null);

/// <summary>
/// Catálogos generales: monedas, formas de pago, motivos y divisiones territoriales (SPEC-CORE-002 §5.1). Un elemento sin empresa es de la
/// plataforma: toda empresa lo ve y la API no lo edita. Los de la empresa de la sesión se crean y editan aquí; se desactivan, nunca se
/// borran, y no se desactiva lo que está en uso.
/// </summary>
public sealed class AdministrarCatalogos(
    IConexionOperacion operacion,
    ComandosSql sql,
    IContextoOperacion contexto,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IBitacora bitacora,
    IEnumerable<IUsoDeCatalogo> usos,
    ExtensionesDeModulos extensiones,
    IEnumerable<ITurnosConEfectivoAbiertos> turnos,
    IFormasDePago formas)
{
    private sealed record Catalogo(string Nombre, string Tabla, string Entidad, bool ConTipo, bool ConNivel, bool EsFormaDePago = false)
    {
        public bool LlevaTipo => ConTipo || EsFormaDePago;
    }

    private static readonly string[] TiposDeFormaDePago = [FormaDePagoInfo.TipoEfectivo, FormaDePagoInfo.TipoElectronico, FormaDePagoInfo.TipoOtro];

    private static readonly Catalogo[] Catalogos =
    [
        new("monedas", "core_moneda", "moneda", false, false),
        new("formas-pago", "core_forma_pago", "forma_pago", false, false, true),
        new("motivos", "core_motivo", "motivo", true, false),
        new("divisiones-territoriales", "core_division_territorial", "division_territorial", false, true),
    ];

    /// <summary>Los tipos de motivo que declaran los módulos habilitados, para que la pantalla los ofrezca con nombre.</summary>
    public IReadOnlyList<TipoDeMotivoDeclarado> TiposDeMotivo() => extensiones.TiposDeMotivo();

    /// <summary>Un motivo nuevo solo lleva un tipo que algún módulo declara; uno que ya existe conserva el que tiene aunque hoy nadie lo declare.</summary>
    private bool TipoNoDeclarado(Catalogo c, string? tipo, string? tipoActual) =>
        c.Nombre == "motivos" && !string.IsNullOrWhiteSpace(tipo) && tipo.Trim() != tipoActual && !extensiones.TiposDeMotivo().Any(t => t.Clave == tipo.Trim());

    /// <summary>El nombre del catálogo es de la lista; otro nombre responde 404. La tabla sale de la lista, nunca del cliente.</summary>
    private static Catalogo? Buscar(string nombre) => Catalogos.FirstOrDefault(c => c.Nombre == nombre);

    private static string Columnas(Catalogo c) =>
        "id, clave, descripcion, activo, version, " + (c.LlevaTipo ? "tipo" : "NULL") + ", " + (c.ConNivel ? "nivel" : "NULL") + ", " + (c.ConNivel ? "padre_id" : "NULL") + ", "
        + (c.EsFormaDePago ? "requiere_referencia" : "NULL");

    private static ElementoDeCatalogoDto Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetBoolean(3), l.GetInt32(4), ComandosSql.TextoONulo(l, 5), ComandosSql.TextoONulo(l, 6), ComandosSql.GuidONulo(l, 7), l.IsDBNull(8) ? null : l.GetBoolean(8));

    public async Task<Resultado<PaginaDeDatos<ElementoDeCatalogoDto>>> ListarAsync(string nombre, bool? activo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        if (Buscar(nombre) is not { } c)
        {
            return Resultado.Fallo<PaginaDeDatos<ElementoDeCatalogoDto>>(ErroresCore.NoExiste("Catálogo"));
        }

        var empresa = contexto.SesionRequerida.EmpresaId;
        const string Donde = " WHERE (empresa_id IS NULL OR empresa_id = @e) AND (@a IS NULL OR activo = @a)";
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM {c.Tabla}{Donde}", cancelacion, ("@e", empresa), ("@a", activo));
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas(c)} FROM {c.Tabla}{Donde} ORDER BY clave LIMIT @n OFFSET @o", Mapa, cancelacion, ("@e", empresa), ("@a", activo), ("@n", pagina.Tamano), ("@o", pagina.Saltar));
        return Resultado.Correcto(new PaginaDeDatos<ElementoDeCatalogoDto>(filas, pagina.Pagina, pagina.Tamano, total));
    }

    public Task<Resultado<ElementoDeCatalogoDto>> CrearAsync(string nombre, CuerpoDeCatalogo cuerpo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cuerpo);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (Buscar(nombre) is not { } c)
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresCore.NoExiste("Catálogo"));
                }

                var errores = Validar(c, cuerpo);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresCore.DatosInvalidos(errores));
                }

                if (TipoNoDeclarado(c, cuerpo.Tipo, null))
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresTransversales.MotivoTipoNoDeclarado());
                }

                var sesion = contexto.SesionRequerida;
                if (c.ConNivel && cuerpo.PadreId is { } padre && await sql.ContarAsync(
                    $"SELECT COUNT(*) FROM {c.Tabla} WHERE id = @p AND (empresa_id IS NULL OR empresa_id = @e)", ct, ("@p", padre), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresCore.DatosInvalidos([new DetalleError("padreId", "No existe.")]));
                }

                var clave = cuerpo.Clave!.Trim();
                if (await ClaveRepetidaAsync(c, clave, null, sesion.EmpresaId, ct))
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresTransversales.CatalogoClaveRepetida());
                }

                var efectivoAntes = await EfectivoVigenteAsync(c, sesion.EmpresaId, ct);
                var id = identificadores.Nuevo();
                var columnas = "id, empresa_id, clave, descripcion, activo" + (c.LlevaTipo ? ", tipo" : string.Empty) + (c.ConNivel ? ", nivel, padre_id" : string.Empty) + (c.EsFormaDePago ? ", requiere_referencia" : string.Empty);
                var valores = "@id, @e, @c, @d, @a" + (c.LlevaTipo ? ", @t" : string.Empty) + (c.ConNivel ? ", @n, @p" : string.Empty) + (c.EsFormaDePago ? ", @r" : string.Empty);
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO {c.Tabla} ({columnas}, creado_en, creado_por, dispositivo_id, version) VALUES ({valores}, @ahora, @u, @disp, 1)",
                        ct,
                        ("@id", id), ("@e", sesion.EmpresaId), ("@c", clave), ("@d", cuerpo.Descripcion!.Trim()), ("@a", cuerpo.Activo ?? true), ("@t", TipoDe(cuerpo)),
                        ("@n", cuerpo.Nivel?.Trim()), ("@p", cuerpo.PadreId), ("@r", cuerpo.RequiereReferencia ?? false), ("@ahora", reloj.Ahora), ("@u", sesion.UsuarioId), ("@disp", sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId));
                }
                catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresTransversales.CatalogoClaveRepetida());
                }

                // DEC-175: dar de alta una forma en efectivo de clave menor cambia la vigente. El fallo revierte el alta.
                if (await AlteraElEfectivoConTurnosAsync(c, efectivoAntes, sesion.EmpresaId, ct))
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(EfectivoVigenteConTurnosAbiertos());
                }

                var creado = new ElementoDeCatalogoDto(id, clave, cuerpo.Descripcion!.Trim(), cuerpo.Activo ?? true, 1, c.LlevaTipo ? TipoDe(cuerpo) : null, c.ConNivel ? cuerpo.Nivel?.Trim() : null, c.ConNivel ? cuerpo.PadreId : null,
                    c.EsFormaDePago ? cuerpo.RequiereReferencia ?? false : null);
                await bitacora.RegistrarAsync(new EntradaDeBitacora(c.Entidad, id, "alta", null, Valores(creado)), ct);
                return Resultado.Correcto(creado);
            },
            cancelacion);
    }

    public Task<Resultado<ElementoDeCatalogoDto>> EditarAsync(string nombre, Guid id, CuerpoDeCatalogo cuerpo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cuerpo);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (Buscar(nombre) is not { } c)
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresCore.NoExiste("Catálogo"));
                }

                var sesion = contexto.SesionRequerida;
                var actuales = await sql.ListarAsync(
                    $"SELECT {Columnas(c)} FROM {c.Tabla} WHERE id = @id AND empresa_id = @e FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId));
                if (actuales.Count == 0)
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresCore.NoExiste("Elemento del catálogo"));
                }

                var actual = actuales[0];
                if (cuerpo.Version != actual.Version)
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresCore.VersionObsoleta("Elemento del catálogo"));
                }

                var errores = Validar(c, cuerpo);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresCore.DatosInvalidos(errores));
                }

                if (TipoNoDeclarado(c, cuerpo.Tipo, actual.Tipo))
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresTransversales.MotivoTipoNoDeclarado());
                }

                var clave = cuerpo.Clave!.Trim();
                if (clave != actual.Clave && await ClaveRepetidaAsync(c, clave, id, sesion.EmpresaId, ct))
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresTransversales.CatalogoClaveRepetida());
                }

                var activo = cuerpo.Activo ?? actual.Activo;
                if (((actual.Activo && !activo) || clave != actual.Clave) && await EstaEnUsoAsync(c, actual, ct))
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresTransversales.CatalogoEnUso());
                }

                // DEC-173: una forma en efectivo no se desactiva mientras algún módulo tenga turnos de caja abiertos en la empresa. Solo la desactivación.
                if (c.EsFormaDePago && actual.Activo && !activo && actual.Tipo == FormaDePagoInfo.TipoEfectivo && await HayTurnosAbiertosAsync(sesion.EmpresaId, ct))
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresTransversales.EfectivoConTurnosAbiertos());
                }

                var nuevo = actual with
                {
                    Clave = clave,
                    Descripcion = cuerpo.Descripcion!.Trim(),
                    Activo = activo,
                    Version = actual.Version + 1,
                    Tipo = c.LlevaTipo ? TipoDe(cuerpo) : null,
                    RequiereReferencia = c.EsFormaDePago ? cuerpo.RequiereReferencia ?? actual.RequiereReferencia ?? false : null,
                    Nivel = c.ConNivel ? cuerpo.Nivel?.Trim() : null,
                    PadreId = c.ConNivel ? cuerpo.PadreId : null,
                };
                var asignaciones = "clave = @c, descripcion = @d, activo = @a" + (c.LlevaTipo ? ", tipo = @t" : string.Empty) + (c.ConNivel ? ", nivel = @n, padre_id = @p" : string.Empty)
                    + (c.EsFormaDePago ? ", requiere_referencia = @r" : string.Empty);
                var efectivoAntes = await EfectivoVigenteAsync(c, sesion.EmpresaId, ct);
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"UPDATE {c.Tabla} SET {asignaciones}, version = version + 1, actualizado_en = @ahora, actualizado_por = @u WHERE id = @id",
                        ct, ("@c", nuevo.Clave), ("@d", nuevo.Descripcion), ("@a", nuevo.Activo), ("@t", nuevo.Tipo), ("@n", nuevo.Nivel), ("@p", nuevo.PadreId), ("@r", nuevo.RequiereReferencia ?? false),
                        ("@ahora", reloj.Ahora), ("@u", sesion.UsuarioId), ("@id", id));
                }
                catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(ErroresTransversales.CatalogoClaveRepetida());
                }

                // DEC-175: cambiar el tipo o la clave de la vigente, o reactivar o convertir a efectivo otra de clave menor, cambia la vigente. El fallo revierte el cambio.
                if (await AlteraElEfectivoConTurnosAsync(c, efectivoAntes, sesion.EmpresaId, ct))
                {
                    return Resultado.Fallo<ElementoDeCatalogoDto>(EfectivoVigenteConTurnosAbiertos());
                }

                await bitacora.RegistrarAsync(new EntradaDeBitacora(c.Entidad, id, activo == actual.Activo ? "cambio" : (activo ? "reactivar" : "desactivar"), Valores(actual), Valores(nuevo)), ct);
                return Resultado.Correcto(nuevo);
            },
            cancelacion);
    }

    private async Task<bool> HayTurnosAbiertosAsync(Guid empresaId, CancellationToken ct)
    {
        foreach (var modulo in turnos)
        {
            if (await modulo.HayTurnosAbiertosAsync(empresaId, ct))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>La clave de la forma en efectivo que hoy recibe el fondo y los movimientos de caja; nula en los demás catálogos.</summary>
    private async Task<string?> EfectivoVigenteAsync(Catalogo c, Guid empresaId, CancellationToken ct) => c.EsFormaDePago ? await formas.ClaveDeEfectivoAsync(empresaId, ct) : null;

    /// <summary>
    /// DEC-175: verdadero si lo ya escrito en esta transacción cambió la forma en efectivo vigente y la empresa tiene turnos abiertos. Se compara el resultado,
    /// no la vía, y los turnos se preguntan después de escribir. Si no había ninguna forma en efectivo, no hay vigente que alterar.
    /// </summary>
    private async Task<bool> AlteraElEfectivoConTurnosAsync(Catalogo c, string? antes, Guid empresaId, CancellationToken ct) =>
        antes is not null && await EfectivoVigenteAsync(c, empresaId, ct) != antes && await HayTurnosAbiertosAsync(empresaId, ct);

    private static ErrorRegla EfectivoVigenteConTurnosAbiertos() =>
        new(
            ErroresTransversales.CodigoEfectivoConTurnosAbiertos,
            "No se puede cambiar cuál es la forma de pago en efectivo vigente mientras haya turnos de caja abiertos en la empresa: haz el corte de esos turnos y vuelve a intentarlo (DEC-175).",
            [new DetalleError("tipo", "Hay turnos de caja abiertos.")]);

    private static string? TipoDe(CuerpoDeCatalogo cuerpo) => string.IsNullOrWhiteSpace(cuerpo.Tipo) ? null : cuerpo.Tipo.Trim();

    private static List<DetalleError> Validar(Catalogo c, CuerpoDeCatalogo cuerpo)
    {
        var errores = new List<DetalleError>();
        if (string.IsNullOrWhiteSpace(cuerpo.Clave) || cuerpo.Clave.Trim().Length > 20)
        {
            errores.Add(new DetalleError("clave", "Es obligatoria, de 1 a 20 caracteres."));
        }

        if (string.IsNullOrWhiteSpace(cuerpo.Descripcion) || cuerpo.Descripcion.Trim().Length > 200)
        {
            errores.Add(new DetalleError("descripcion", "Es obligatoria, de 1 a 200 caracteres."));
        }

        if (c.ConTipo && (string.IsNullOrWhiteSpace(cuerpo.Tipo) || cuerpo.Tipo.Trim().Length > 40))
        {
            errores.Add(new DetalleError("tipo", "Es obligatorio, de 1 a 40 caracteres."));
        }

        if (c.EsFormaDePago && !string.IsNullOrWhiteSpace(cuerpo.Tipo) && !TiposDeFormaDePago.Contains(cuerpo.Tipo.Trim()))
        {
            errores.Add(new DetalleError("tipo", "Debe ser efectivo, electronico u otro."));
        }

        if (c.ConNivel && (string.IsNullOrWhiteSpace(cuerpo.Nivel) || cuerpo.Nivel.Trim().Length > 40))
        {
            errores.Add(new DetalleError("nivel", "Es obligatorio, de 1 a 40 caracteres."));
        }

        return errores;
    }

    private async Task<bool> ClaveRepetidaAsync(Catalogo c, string clave, Guid? excepto, Guid empresaId, CancellationToken ct) =>
        await sql.ContarAsync(
            $"SELECT COUNT(*) FROM {c.Tabla} WHERE clave = @c AND (empresa_id IS NULL OR empresa_id = @e) AND (@x IS NULL OR id <> @x)", ct, ("@c", clave), ("@e", empresaId), ("@x", excepto)) > 0;

    /// <summary>En uso: lo declara algún módulo, o (monedas) la usa como moneda la empresa de la sesión, o cualquiera si la moneda es de la plataforma.</summary>
    private async Task<bool> EstaEnUsoAsync(Catalogo c, ElementoDeCatalogoDto e, CancellationToken ct)
    {
        // BR-CORE-001: una moneda propia solo la usa su empresa; otra puede tener una propia con la misma clave.
        if (c.Nombre == "monedas" && await sql.ContarAsync(
            "SELECT COUNT(*) FROM core_empresa WHERE moneda = @m AND (id = @e OR EXISTS (SELECT 1 FROM core_moneda WHERE id = @id AND empresa_id IS NULL))",
            ct, ("@m", e.Clave), ("@e", contexto.SesionRequerida.EmpresaId), ("@id", e.Id)) > 0)
        {
            return true;
        }

        foreach (var uso in usos)
        {
            if (await uso.EstaEnUsoAsync(c.Nombre, e.Id, e.Clave, ct))
            {
                return true;
            }
        }

        return false;
    }

    private static Dictionary<string, object?> Valores(ElementoDeCatalogoDto e) => new()
    {
        ["clave"] = e.Clave,
        ["descripcion"] = e.Descripcion,
        ["activo"] = e.Activo,
        ["tipo"] = e.Tipo,
        ["requiereReferencia"] = e.RequiereReferencia,
        ["nivel"] = e.Nivel,
        ["padreId"] = e.PadreId,
    };
}
