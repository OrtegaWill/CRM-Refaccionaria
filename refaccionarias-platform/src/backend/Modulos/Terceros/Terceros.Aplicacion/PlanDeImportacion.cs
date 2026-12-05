using System.Data.Common;
using System.Globalization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Dominio;

namespace Plataforma.Terceros.Aplicacion;

/// <summary>Un error o una advertencia de una fila (SPEC-TER-001 §14.2 y §14.7). El mensaje no repite teléfonos, correos ni identificadores.</summary>
public sealed record ErrorDeFila(int Fila, string? Columna, string Codigo, string Mensaje);

/// <summary>Los valores de una fila ya leídos y comprobados en su forma.</summary>
internal sealed record EntradaDeFila(
    FilaDeArchivo Fila,
    string Clave,
    string? Nombre,
    string? Tipo,
    string? Comercial,
    string? Identificador,
    IReadOnlyList<string> Roles,
    decimal? Porcentaje,
    decimal? Tope,
    DateOnly? Desde,
    DateOnly? Hasta,
    int? Plazo)
{
    public bool TraeContacto => Alguna("contacto_nombre", "contacto_puesto", "telefono", "telefono_alterno", "correo");

    public bool TraeCondicionesDeCliente => Alguna("lista_precio", "descuento_porcentaje", "descuento_tope", "descuento_desde", "descuento_hasta");

    public bool TraeCondicionesDeProveedor => Alguna("condiciones_pago", "plazo_entrega_dias", "moneda");

    private bool Alguna(params string[] columnas) => columnas.Any(c => Fila[c] is not null);
}

/// <summary>Lo que la fila hará: <c>Actual</c> nulo es un alta. Cada hijo nulo no cambia.</summary>
internal sealed class PlanDeFila
{
    public required int Fila { get; init; }

    public required Guid? TerceroId { get; init; }

    public TerceroDto? Actual { get; init; }

    public required string TipoPersona { get; init; }

    public required string Nombre { get; init; }

    public string? NombreComercial { get; init; }

    public string? Identificador { get; init; }

    /// <summary>La llave única del identificador: nula si es genérico.</summary>
    public string? ClaveDeIdentificador { get; init; }

    public Guid? ClasificacionId { get; init; }

    public bool Incompleto { get; init; }

    public required string ClaveExterna { get; init; }

    public IReadOnlyList<string> RolesNuevos { get; init; } = [];

    public (ContactoDto? Antes, ContactoDto Despues)? Contacto { get; set; }

    public (DireccionDto? Antes, DireccionDto Despues)? Direccion { get; set; }

    public (CondicionDeClienteDto Antes, CondicionDeClienteDto Despues)? Cliente { get; set; }

    public (CondicionDeProveedorDto Antes, CondicionDeProveedorDto Despues)? Proveedor { get; set; }

    public bool Nuevo => TerceroId is null;

    public bool CambiaFicha => Actual is { } a
        && (a.TipoPersona != TipoPersona || a.Nombre != Nombre || a.NombreComercial != NombreComercial || a.IdentificadorFiscal != Identificador
            || a.ClasificacionId != ClasificacionId || a.Incompleto != Incompleto || (a.ClaveExterna is null));

    public bool SinCambio => !Nuevo && !CambiaFicha && RolesNuevos.Count == 0 && Contacto is null && Direccion is null && Cliente is null && Proveedor is null;
}

internal sealed record PlanDeImportacion(IReadOnlyList<PlanDeFila> Filas, List<ErrorDeFila> Errores, List<ErrorDeFila> Advertencias)
{
    public int Creados => Filas.Count(f => f.Nuevo);

    public int SinCambio => Filas.Count(f => f.SinCambio);

    public int Actualizados => Filas.Count - Creados - SinCambio;
}

/// <summary>
/// Valida todas las filas contra los datos del momento y decide qué hará cada una (SPEC-TER-001 §14.5 a §14.7). No escribe. Con
/// <c>bloquear</c> deja bloqueadas las fichas que se van a cambiar (el tercero antes que sus hijos) hasta que termine la transacción.
/// </summary>
public sealed class PlanificadorDeImportacion(
    ComandosSql sql,
    BuscadorDeDuplicados duplicados,
    IListasPrecioPorClave listas,
    IMonedasPorClave monedas,
    IPeriodosDeReporte periodos)
{
    private const int Lote = 500;

    private static readonly string[] ColumnasDeDireccion = ["calle", "numero_exterior", "numero_interior", "colonia", "municipio", "estado", "codigo_postal", "pais", "referencias"];

    private sealed record Referencias(
        IReadOnlyDictionary<string, Guid> Clasificaciones, IReadOnlyDictionary<string, Guid> Listas, IReadOnlyDictionary<string, Guid> Monedas,
        IReadOnlyDictionary<DateOnly, DiaDelPeriodo> Dias);

    private sealed record Detalle(
        Dictionary<Guid, TerceroDto> Terceros, Dictionary<Guid, ContactoDto> Principales, ILookup<(Guid, string), DireccionDto> Direcciones,
        Dictionary<Guid, CondicionDeClienteDto> Clientes, Dictionary<Guid, CondicionDeProveedorDto> Proveedores);

    internal async Task<PlanDeImportacion> PlanificarAsync(Guid empresaId, Guid sucursalId, IReadOnlyList<FilaDeArchivo> filas, bool bloquear, CancellationToken ct)
    {
        var errores = new List<ErrorDeFila>();
        var entradas = filas.Select(f => Leer(f, errores)).ToList();
        var repetidas = Repetidas(entradas, e => e.Clave.Length > 0 ? e.Clave : null);
        errores.AddRange(repetidas.Select(n => Repetida(n, "clave_externa", "La clave externa viene en más de una fila.")));
        errores.AddRange(Repetidas(entradas, e => Resoluble(e.Identificador)).Select(n => Repetida(n, "identificador_fiscal", "El identificador fiscal viene en más de una fila.")));

        var (porClave, porIdentificador) = await ExistentesAsync(empresaId, entradas, ct);
        if (bloquear)
        {
            foreach (var lote in porClave.Values.Concat(porIdentificador.Values.Select(x => x.Id)).Distinct().Order().Chunk(Lote))
            {
                _ = await sql.ListarAsync(
                    $"SELECT id FROM ter_tercero WHERE empresa_id = @e AND id IN ({Utiles.ListaDeParametros("@i", lote.Length)}) ORDER BY id FOR UPDATE",
                    l => l.GetGuid(0), ct, [("@e", empresaId), .. Utiles.Parametros("@i", lote)]);
            }

            (porClave, porIdentificador) = await ExistentesAsync(empresaId, entradas, ct);
        }

        // §14.5: la clave manda; si no existe, el identificador fiscal de una ficha sin clave; en otro caso, se crea.
        var destinos = new List<(EntradaDeFila Entrada, Guid? Id)>();
        foreach (var e in entradas.Where(e => e.Clave.Length > 0))
        {
            var identificador = Resoluble(e.Identificador);
            (Guid Id, string? Clave)? duenio = identificador is not null && porIdentificador.TryGetValue(identificador, out var d) ? d : null;
            if (porClave.TryGetValue(e.Clave, out var id))
            {
                if (duenio is { } otro && otro.Id != id)
                {
                    errores.Add(new ErrorDeFila(e.Fila.Numero, "identificador_fiscal", ErroresTerceros.CodigoIdentificadorRepetido, "El identificador fiscal es de otra ficha."));
                }

                destinos.Add((e, id));
            }
            else if (duenio is { } ficha)
            {
                if (ficha.Clave is not null)
                {
                    errores.Add(new ErrorDeFila(e.Fila.Numero, "identificador_fiscal", ErroresTerceros.CodigoImportacionAmbigua, "La ficha con ese identificador fiscal tiene otra clave externa."));
                }

                destinos.Add((e, ficha.Id));
            }
            else
            {
                destinos.Add((e, null));
            }
        }

        foreach (var grupo in destinos.Where(d => d.Id is not null).GroupBy(d => d.Id).Where(g => g.Count() > 1))
        {
            errores.AddRange(grupo.Where(d => !repetidas.Contains(d.Entrada.Fila.Numero)).Select(d => Repetida(d.Entrada.Fila.Numero, "clave_externa", "Dos filas resuelven a la misma ficha.")));
        }

        var detalle = await DetalleAsync(empresaId, [.. destinos.Where(d => d.Id is not null).Select(d => d.Id!.Value).Distinct()], ct);
        var referencias = await ReferenciasAsync(empresaId, sucursalId, entradas, ct);
        var planes = new List<PlanDeFila>(destinos.Count);
        var advertencias = new List<ErrorDeFila>();
        var conError = errores.Select(x => x.Fila).ToHashSet();
        foreach (var (entrada, id) in destinos)
        {
            var antes = errores.Count;
            var plan = Planear(entrada, id is { } i ? detalle.Terceros[i] : null, detalle, referencias, errores);
            if (plan is null || errores.Count > antes || conError.Contains(entrada.Fila.Numero))
            {
                continue;
            }

            planes.Add(plan);
            if (plan.Incompleto)
            {
                advertencias.Add(new ErrorDeFila(plan.Fila, "tipo_persona", ErroresTerceros.CodigoImportacionFichaIncompleta, "La ficha queda incompleta: falta confirmar el tipo de persona."));
            }

            if (plan.Actual?.Estado == "inactivo")
            {
                advertencias.Add(new ErrorDeFila(plan.Fila, null, ErroresTerceros.CodigoImportacionTerceroInactivo, "Actualiza una ficha inactiva, que sigue inactiva."));
            }
        }

        await AdvertirDuplicadosAsync(empresaId, [.. planes.Where(p => p.Nuevo)], advertencias, ct);
        errores.Sort((a, b) => a.Fila.CompareTo(b.Fila));
        advertencias.Sort((a, b) => a.Fila.CompareTo(b.Fila));
        return new PlanDeImportacion(planes, errores, advertencias);
    }

    private static ErrorDeFila Repetida(int fila, string columna, string mensaje) => new(fila, columna, ErroresTerceros.CodigoImportacionFilaRepetida, mensaje);

    /// <summary>El identificador que sirve para resolver: los genéricos no resuelven ni cuentan como repetidos.</summary>
    private string? Resoluble(string? identificador) => identificador is not null && !duplicados.EsGenerico(identificador) ? identificador : null;

    private static HashSet<int> Repetidas(IEnumerable<EntradaDeFila> entradas, Func<EntradaDeFila, string?> llave) =>
        [.. entradas.Where(e => llave(e) is not null).GroupBy(e => llave(e)!, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).SelectMany(g => g).Select(e => e.Fila.Numero)];

    private static EntradaDeFila Leer(FilaDeArchivo f, List<ErrorDeFila> errores)
    {
        void Error(string? columna, string codigo, string mensaje) => errores.Add(new ErrorDeFila(f.Numero, columna, codigo, mensaje));
        void Dato(string columna, string mensaje) => Error(columna, ErroresTerceros.CodigoDatosInvalidos, mensaje);
        string? Texto(string columna, int maximo)
        {
            var detalle = new List<DetalleError>();
            var valor = Validacion.TextoOpcional(columna, f[columna], maximo, detalle);
            detalle.ForEach(d => Dato(d.Campo, d.Mensaje));
            return valor;
        }

        if (f.SobranCeldas)
        {
            Error(null, ErroresTerceros.CodigoDatosInvalidos, "La fila trae más celdas que el encabezado.");
        }

        var clave = Texto("clave_externa", 50)?.Normalize() ?? string.Empty;
        if (clave.Length == 0)
        {
            Dato("clave_externa", "Es obligatoria.");
        }

        var nombre = Texto("nombre", 200);
        var tipo = f["tipo_persona"];
        if (tipo is not (null or "fisica" or "moral"))
        {
            Dato("tipo_persona", "Debe ser «fisica» o «moral».");
        }

        var comercial = Texto("nombre_comercial", 200);
        var identificador = Validacion.IdentificadorFiscal(Texto("identificador_fiscal", 20));
        var roles = f["roles"] is { } r ? r.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct().ToList() : [];
        if (roles.Any(x => x is not ("cliente" or "proveedor")))
        {
            Error("roles", ErroresTerceros.CodigoRolNoValido, "La importación admite «cliente», «proveedor» o ambos separados por «|».");
        }

        foreach (var (columna, maximo) in new[]
        {
            ("contacto_nombre", 200), ("contacto_puesto", 100), ("telefono", 30), ("telefono_alterno", 30), ("correo", 200), ("calle", 200), ("numero_exterior", 30),
            ("numero_interior", 30), ("colonia", 100), ("municipio", 100), ("estado", 100), ("codigo_postal", 10), ("pais", 100), ("referencias", 500), ("condiciones_pago", 500),
        })
        {
            _ = Texto(columna, maximo);
        }

        var tipoDeDireccion = f["direccion_tipo"];
        if (tipoDeDireccion is not (null or "fiscal" or "entrega" or "cobranza"))
        {
            Error("direccion_tipo", ErroresTerceros.CodigoDireccionTipoNoValido, "Debe ser «fiscal», «entrega» o «cobranza».");
        }
        else if (tipoDeDireccion is null && ColumnasDeDireccion.Any(c => f[c] is not null))
        {
            Dato("direccion_tipo", "Es obligatorio si la fila trae datos de dirección.");
        }

        decimal? Numero(string columna, string codigoDeRango, Func<decimal, bool> enRango)
        {
            if (f[columna] is not { } texto)
            {
                return null;
            }

            if (!decimal.TryParse(texto, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n))
            {
                Dato(columna, "No es un número con punto decimal.");
                return null;
            }

            if (!enRango(n) || Math.Round(n, 4) != n)
            {
                Error(columna, codigoDeRango, "Está fuera de rango (hasta cuatro decimales).");
                return null;
            }

            return n;
        }

        DateOnly? Fecha(string columna)
        {
            if (f[columna] is not { } texto)
            {
                return null;
            }

            if (DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is >= 1900 and <= 9998)
            {
                return d;
            }

            Dato(columna, "No es una fecha AAAA-MM-DD.");
            return null;
        }

        var porcentaje = Numero("descuento_porcentaje", ErroresTerceros.CodigoCondicionPorcentaje, n => n is >= 0m and <= 100m);
        var tope = Numero("descuento_tope", ErroresTerceros.CodigoCondicionTope, n => n is > 0m and <= 100m);
        var desde = Fecha("descuento_desde");
        var hasta = Fecha("descuento_hasta");
        int? plazo = null;
        if (f["plazo_entrega_dias"] is { } dias)
        {
            if (int.TryParse(dias, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            {
                plazo = n;
            }
            else
            {
                Dato("plazo_entrega_dias", "Es un entero de 0 en adelante.");
            }
        }

        return new EntradaDeFila(f, clave, nombre, tipo is "fisica" or "moral" ? tipo : null, comercial, identificador, roles, porcentaje, tope, desde, hasta, plazo);
    }

    private async Task<(Dictionary<string, Guid> PorClave, Dictionary<string, (Guid Id, string? Clave)> PorIdentificador)> ExistentesAsync(
        Guid empresaId, IReadOnlyList<EntradaDeFila> entradas, CancellationToken ct)
    {
        var porClave = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var lote in entradas.Select(e => e.Clave).Where(c => c.Length is > 0 and <= 50).Distinct(StringComparer.OrdinalIgnoreCase).Chunk(Lote))
        {
            foreach (var (clave, id) in await sql.ListarAsync(
                $"SELECT clave_externa, id FROM ter_tercero WHERE empresa_id = @e AND clave_externa IN ({Utiles.ListaDeParametros("@c", lote.Length)})",
                l => (l.GetString(0), l.GetGuid(1)), ct, [("@e", empresaId), .. Utiles.Parametros("@c", lote)]))
            {
                porClave[clave.Normalize()] = id;
            }
        }

        var porIdentificador = new Dictionary<string, (Guid, string?)>(StringComparer.OrdinalIgnoreCase);
        foreach (var lote in entradas.Select(e => Resoluble(e.Identificador)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Chunk(Lote))
        {
            foreach (var (identificador, id, clave) in await sql.ListarAsync(
                $"SELECT identificador_fiscal_clave, id, clave_externa FROM ter_tercero WHERE empresa_id = @e AND identificador_fiscal_clave IN ({Utiles.ListaDeParametros("@f", lote.Length)})",
                l => (l.GetString(0), l.GetGuid(1), Lectura.TextoONulo(l, 2)), ct, [("@e", empresaId), .. Utiles.Parametros("@f", lote)]))
            {
                porIdentificador[identificador] = (id, clave);
            }
        }

        return (porClave, porIdentificador);
    }

    private async Task<Detalle> DetalleAsync(Guid empresaId, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var terceros = new Dictionary<Guid, TerceroDto>();
        var principales = new Dictionary<Guid, ContactoDto>();
        var direcciones = new List<(Guid Tercero, DireccionDto Dto)>();
        var clientes = new Dictionary<Guid, CondicionDeClienteDto>();
        var proveedores = new Dictionary<Guid, CondicionDeProveedorDto>();
        var lector = new LectorDeTerceros(sql);
        foreach (var lote in ids.Chunk(Lote))
        {
            foreach (var t in await lector.CargarAsync(empresaId, lote, ct))
            {
                terceros[t.Id] = t;
            }

            var donde = $"WHERE empresa_id = @e AND tercero_id IN ({Utiles.ListaDeParametros("@i", lote.Length)})";
            (string, object?)[] p = [("@e", empresaId), .. Utiles.Parametros("@i", lote)];
            foreach (var (tercero, contacto) in await sql.ListarAsync(
                "SELECT tercero_id, id, nombre, puesto, telefono, telefono_alterno, correo, preferencia_contacto, es_principal, consentimiento_comunicaciones, consentimiento_en, activo, version FROM ter_contacto "
                + donde + " AND es_principal = 1 AND activo = 1",
                l => (l.GetGuid(0), new ContactoDto(
                    l.GetGuid(1), l.GetString(2), Lectura.TextoONulo(l, 3), Lectura.TextoONulo(l, 4), Lectura.TextoONulo(l, 5), Lectura.TextoONulo(l, 6), Lectura.TextoONulo(l, 7),
                    l.GetBoolean(8), l.GetBoolean(9), ComandosSql.FechaONula(l, 10), l.GetBoolean(11), l.GetInt32(12))),
                ct, p))
            {
                principales[tercero] = contacto;
            }

            direcciones.AddRange(await sql.ListarAsync(
                "SELECT tercero_id, id, tipo, calle, numero_exterior, numero_interior, colonia, municipio, estado, codigo_postal, pais, referencias, activo, version FROM ter_direccion "
                + donde + " AND activo = 1",
                (DbDataReader l) => (l.GetGuid(0), new DireccionDto(
                    l.GetGuid(1), l.GetString(2), Lectura.TextoONulo(l, 3), Lectura.TextoONulo(l, 4), Lectura.TextoONulo(l, 5), Lectura.TextoONulo(l, 6), Lectura.TextoONulo(l, 7),
                    Lectura.TextoONulo(l, 8), Lectura.TextoONulo(l, 9), Lectura.TextoONulo(l, 10), Lectura.TextoONulo(l, 11), l.GetBoolean(12), l.GetInt32(13))),
                ct, p));
            foreach (var (tercero, c) in await sql.ListarAsync(
                "SELECT tercero_id, lista_precio_id, descuento_porcentaje, descuento_desde, descuento_hasta, descuento_tope, vendedor_id, version FROM ter_condicion_cliente " + donde,
                l => (l.GetGuid(0), new CondicionDeClienteDto(
                    Lectura.GuidONulo(l, 1), Lectura.DecimalONulo(l, 2), ComandosSql.FechaONula(l, 3), ComandosSql.FechaONula(l, 4), Lectura.DecimalONulo(l, 5), Lectura.GuidONulo(l, 6), l.GetInt32(7))),
                ct, p))
            {
                clientes[tercero] = c;
            }

            foreach (var (tercero, c) in await sql.ListarAsync(
                "SELECT tercero_id, condiciones_pago, plazo_entrega_dias, moneda_id, version FROM ter_condicion_proveedor " + donde,
                l => (l.GetGuid(0), new CondicionDeProveedorDto(Lectura.TextoONulo(l, 1), Lectura.EnteroONulo(l, 2), Lectura.GuidONulo(l, 3), l.GetInt32(4))),
                ct, p))
            {
                proveedores[tercero] = c;
            }
        }

        return new Detalle(terceros, principales, direcciones.ToLookup(d => (d.Tercero, d.Dto.Tipo), d => d.Dto), clientes, proveedores);
    }

    private async Task<Referencias> ReferenciasAsync(Guid empresaId, Guid sucursalId, IReadOnlyList<EntradaDeFila> entradas, CancellationToken ct)
    {
        var clasificaciones = (await sql.ListarAsync(
            "SELECT clave, id FROM ter_clasificacion WHERE empresa_id = @e AND activa = 1", l => (Clave: l.GetString(0), Id: l.GetGuid(1)), ct, ("@e", empresaId)))
            .ToDictionary(x => x.Clave, x => x.Id, StringComparer.Ordinal);
        List<string> Claves(string columna, int maximo) => [.. entradas.Select(e => e.Fila[columna]).OfType<string>().Where(c => c.Length <= maximo).Distinct(StringComparer.Ordinal)];
        var porLista = await listas.ActivasPorClaveAsync(empresaId, Claves("lista_precio", 50), ct);
        var porMoneda = await monedas.ActivasPorClaveAsync(empresaId, Claves("moneda", 20), ct);
        var dias = new Dictionary<DateOnly, DiaDelPeriodo>();
        foreach (var fecha in entradas.SelectMany(e => new[] { e.Desde, e.Hasta }).OfType<DateOnly>().Distinct())
        {
            dias[fecha] = (await periodos.ResolverAsync(empresaId, sucursalId, fecha, fecha, ct)).Dias[0];
        }

        return new Referencias(clasificaciones, porLista, porMoneda, dias);
    }

    private PlanDeFila? Planear(EntradaDeFila e, TerceroDto? actual, Detalle detalle, Referencias referencias, List<ErrorDeFila> errores)
    {
        var numero = e.Fila.Numero;
        var antes = errores.Count;
        void Error(string? columna, string codigo, string mensaje) => errores.Add(new ErrorDeFila(numero, columna, codigo, mensaje));
        if (actual is { EsPublicoGeneral: true })
        {
            Error(null, ErroresTerceros.CodigoPublicoNoEditable, "La fila resolvería al público en general, que ninguna carga cambia (BR-TER-005).");
            return null;
        }

        if (actual is null)
        {
            if (e.Fila["nombre"] is null)
            {
                Error("nombre", ErroresTerceros.CodigoDatosInvalidos, "Es obligatorio en un tercero nuevo.");
            }

            if (e.Fila["roles"] is null)
            {
                Error("roles", ErroresTerceros.CodigoDatosInvalidos, "Son obligatorios en un tercero nuevo.");
            }
        }

        Guid? clasificacion = actual?.ClasificacionId;
        if (e.Fila["clasificacion"] is { } claveDeClasificacion)
        {
            if (referencias.Clasificaciones.TryGetValue(claveDeClasificacion, out var c))
            {
                clasificacion = c;
            }
            else
            {
                Error("clasificacion", ErroresTerceros.CodigoClasificacionNoValida, "La clasificación no existe o está inactiva.");
            }
        }

        var roles = (actual?.Roles ?? []).Union(e.Roles).ToList();
        var nombre = e.Nombre ?? actual?.Nombre ?? string.Empty;
        var identificador = e.Identificador ?? actual?.IdentificadorFiscal;
        var id = actual?.Id;
        var plan = new PlanDeFila
        {
            Fila = numero,
            TerceroId = id,
            Actual = actual,
            TipoPersona = e.Tipo ?? actual?.TipoPersona ?? "fisica",
            Nombre = nombre,
            NombreComercial = e.Comercial ?? actual?.NombreComercial,
            Identificador = identificador,
            ClaveDeIdentificador = Resoluble(identificador),
            ClasificacionId = clasificacion,
            // Confirmar el tipo de persona completa la ficha; un alta sin tipo queda incompleta (IMP-P4).
            Incompleto = e.Tipo is null && (actual?.Incompleto ?? true),
            ClaveExterna = actual?.ClaveExterna ?? e.Clave,
            RolesNuevos = [.. e.Roles.Where(r => actual is null || !actual.Roles.Contains(r))],
        };

        if (e.TraeContacto)
        {
            var vigente = id is { } i ? detalle.Principales.GetValueOrDefault(i) : null;
            var nuevo = vigente is null
                ? new ContactoDto(
                    Guid.Empty, e.Fila["contacto_nombre"] ?? nombre, e.Fila["contacto_puesto"], e.Fila["telefono"], e.Fila["telefono_alterno"], e.Fila["correo"], null,
                    true, false, null, true, 1)
                : vigente with
                {
                    Nombre = e.Fila["contacto_nombre"] ?? vigente.Nombre,
                    Puesto = e.Fila["contacto_puesto"] ?? vigente.Puesto,
                    Telefono = e.Fila["telefono"] ?? vigente.Telefono,
                    TelefonoAlterno = e.Fila["telefono_alterno"] ?? vigente.TelefonoAlterno,
                    Correo = e.Fila["correo"] ?? vigente.Correo,
                };
            if (nuevo.Telefono is null && nuevo.Correo is null)
            {
                Error("telefono", ErroresTerceros.CodigoContactoSinMedio, "El contacto necesita al menos un teléfono o un correo.");
            }

            if (nuevo != vigente)
            {
                plan.Contacto = (vigente, nuevo);
            }
        }

        if (e.Fila["direccion_tipo"] is { } tipo)
        {
            var vigentes = id is { } i ? detalle.Direcciones[(i, tipo)].ToList() : [];
            if (vigentes.Count > 1)
            {
                Error("direccion_tipo", ErroresTerceros.CodigoImportacionAmbigua, "La ficha tiene varias direcciones activas de ese tipo.");
            }
            else
            {
                var vigente = vigentes.Count == 1 ? vigentes[0] : null;
                var nueva = new DireccionDto(
                    vigente?.Id ?? Guid.Empty, tipo, e.Fila["calle"] ?? vigente?.Calle, e.Fila["numero_exterior"] ?? vigente?.NumeroExterior,
                    e.Fila["numero_interior"] ?? vigente?.NumeroInterior, e.Fila["colonia"] ?? vigente?.Colonia, e.Fila["municipio"] ?? vigente?.Municipio,
                    e.Fila["estado"] ?? vigente?.Estado, e.Fila["codigo_postal"] ?? vigente?.CodigoPostal, e.Fila["pais"] ?? vigente?.Pais,
                    e.Fila["referencias"] ?? vigente?.Referencias, true, vigente?.Version ?? 1);
                if (nueva != vigente)
                {
                    plan.Direccion = (vigente, nueva);
                }
            }
        }

        if (e.TraeCondicionesDeCliente)
        {
            if (!roles.Contains("cliente"))
            {
                Error("roles", ErroresTerceros.CodigoCondicionRolNoAsignado, "Las condiciones de venta exigen el rol «cliente».");
            }
            else
            {
                var vigente = (id is { } i ? detalle.Clientes.GetValueOrDefault(i) : null) ?? new CondicionDeClienteDto(null, null, null, null, null, null, 0);
                var lista = vigente.ListaPrecioId;
                if (e.Fila["lista_precio"] is { } claveDeLista)
                {
                    if (referencias.Listas.TryGetValue(claveDeLista, out var l))
                    {
                        lista = l;
                    }
                    else
                    {
                        Error("lista_precio", ErroresTerceros.CodigoCondicionLista, "La lista de precios no existe o está inactiva.");
                    }
                }

                // Las fechas son días en la zona de la sucursal: «desde» el inicio del día y «hasta» su último milisegundo.
                var nueva = vigente with
                {
                    ListaPrecioId = lista,
                    DescuentoPorcentaje = e.Porcentaje ?? vigente.DescuentoPorcentaje,
                    DescuentoTope = e.Tope ?? vigente.DescuentoTope,
                    DescuentoDesde = e.Desde is { } d ? Utiles.Truncar(referencias.Dias[d].Inicio.ToUniversalTime()) : vigente.DescuentoDesde,
                    DescuentoHasta = e.Hasta is { } h ? Utiles.Truncar(referencias.Dias[h].Fin.ToUniversalTime()).AddMilliseconds(-1) : vigente.DescuentoHasta,
                };
                var conFechasMalas = e.Fila["descuento_desde"] is not null && e.Desde is null || e.Fila["descuento_hasta"] is not null && e.Hasta is null;
                if (!conFechasMalas && (((nueva.DescuentoDesde is not null || nueva.DescuentoHasta is not null) && nueva.DescuentoPorcentaje is null && e.Fila["descuento_porcentaje"] is null)
                    || (nueva.DescuentoDesde is { } desde && nueva.DescuentoHasta is { } hasta && hasta < desde)))
                {
                    Error("descuento_hasta", ErroresTerceros.CodigoCondicionVigencia, "La vigencia exige porcentaje y «hasta» no puede ser anterior a «desde».");
                }

                if (nueva != vigente)
                {
                    plan.Cliente = (vigente, nueva);
                }
            }
        }

        if (e.TraeCondicionesDeProveedor)
        {
            if (!roles.Contains("proveedor"))
            {
                Error("roles", ErroresTerceros.CodigoCondicionRolNoAsignado, "Las condiciones de compra exigen el rol «proveedor».");
            }
            else
            {
                var vigente = (id is { } i ? detalle.Proveedores.GetValueOrDefault(i) : null) ?? new CondicionDeProveedorDto(null, null, null, 0);
                var moneda = vigente.MonedaId;
                if (e.Fila["moneda"] is { } claveDeMoneda)
                {
                    if (referencias.Monedas.TryGetValue(claveDeMoneda, out var m))
                    {
                        moneda = m;
                    }
                    else
                    {
                        Error("moneda", ErroresTerceros.CodigoCondicionMoneda, "La moneda no existe o está inactiva.");
                    }
                }

                var nueva = vigente with { CondicionesPago = e.Fila["condiciones_pago"] ?? vigente.CondicionesPago, PlazoEntregaDias = e.Plazo ?? vigente.PlazoEntregaDias, MonedaId = moneda };
                if (nueva != vigente)
                {
                    plan.Proveedor = (vigente, nueva);
                }
            }
        }

        return errores.Count == antes ? plan : null;
    }

    /// <summary>
    /// Teléfono exacto o nombre parecido (§5.1) con otra ficha u otra fila: solo advierten. El nombre se compara por las variantes de quitar una letra
    /// (dos textos que difieren en una sola comparten alguna), así que no se recorta ningún candidato.
    /// </summary>
    private async Task AdvertirDuplicadosAsync(Guid empresaId, IReadOnlyList<PlanDeFila> nuevos, List<ErrorDeFila> advertencias, CancellationToken ct)
    {
        if (nuevos.Count == 0)
        {
            return;
        }

        var avisadas = new Dictionary<int, string>();
        var porNombre = nuevos.Select(p => (p.Fila, Nombre: TextoDeBusqueda.Normalizar(p.Nombre))).Where(x => x.Nombre.Length > 0)
            .GroupBy(x => x.Nombre, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(x => x.Fila).ToList(), StringComparer.Ordinal);
        var indice = new Dictionary<int, List<string>>();
        void Avisar(string nombre) => porNombre[nombre].ForEach(f => avisadas.TryAdd(f, "nombre"));
        foreach (var (nombre, filas) in porNombre)
        {
            if (filas.Count > 1)
            {
                Avisar(nombre);
            }

            foreach (var variante in Variantes(nombre))
            {
                if (!indice.TryGetValue(variante, out var lista))
                {
                    indice[variante] = lista = [];
                }

                foreach (var otro in lista)
                {
                    if (otro != nombre && TextoDeBusqueda.DiferenAComoMucho1(nombre, otro))
                    {
                        Avisar(nombre);
                        Avisar(otro);
                    }
                }

                lista.Add(nombre);
            }
        }

        if (porNombre.Count > 0)
        {
            var minimo = porNombre.Keys.Min(n => n.Length) - 1;
            var maximo = porNombre.Keys.Max(n => n.Length) + 1;
            var (largo, ultimo) = (minimo, Guid.Empty);
            while (true)
            {
                var pagina = await sql.ListarAsync(
                    "SELECT id, longitud_busqueda, nombre_busqueda FROM ter_tercero WHERE empresa_id = @e AND longitud_busqueda <= @max "
                    + "AND (longitud_busqueda > @l OR (longitud_busqueda = @l AND id > @u)) ORDER BY longitud_busqueda, id LIMIT 5000",
                    l => (Id: l.GetGuid(0), Largo: Convert.ToInt32(l.GetValue(1), CultureInfo.InvariantCulture), Nombre: l.GetString(2)), ct,
                    ("@e", empresaId), ("@max", maximo), ("@l", largo), ("@u", ultimo));
                if (pagina.Count == 0)
                {
                    break;
                }

                foreach (var existente in pagina)
                {
                    foreach (var variante in Variantes(existente.Nombre))
                    {
                        if (indice.TryGetValue(variante, out var lista))
                        {
                            foreach (var nombre in lista.Where(n => TextoDeBusqueda.DiferenAComoMucho1(n, existente.Nombre)))
                            {
                                Avisar(nombre);
                            }
                        }
                    }
                }

                (largo, ultimo) = (pagina[^1].Largo, pagina[^1].Id);
            }
        }

        var porTelefono = nuevos.Where(p => p.Contacto is not null)
            .SelectMany(p => new[] { p.Contacto!.Value.Despues.Telefono, p.Contacto!.Value.Despues.TelefonoAlterno }.OfType<string>().Distinct().Select(t => (p.Fila, Telefono: t)))
            .GroupBy(x => x.Telefono, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Select(x => x.Fila).ToList(), StringComparer.OrdinalIgnoreCase);
        if (porTelefono.Count > 0)
        {
            var existentes = await sql.ListarAsync(
                "SELECT telefono, telefono_alterno FROM ter_contacto WHERE empresa_id = @e AND activo = 1 AND (telefono IS NOT NULL OR telefono_alterno IS NOT NULL)",
                l => (Lectura.TextoONulo(l, 0), Lectura.TextoONulo(l, 1)), ct, ("@e", empresaId));
            var conocidos = existentes.SelectMany(x => new[] { x.Item1, x.Item2 }).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (telefono, filas) in porTelefono)
            {
                if (filas.Count > 1 || conocidos.Contains(telefono))
                {
                    filas.ForEach(f => avisadas.TryAdd(f, "telefono"));
                }
            }
        }

        advertencias.AddRange(avisadas.Select(a => new ErrorDeFila(
            a.Key, a.Value, ErroresTerceros.CodigoImportacionPosibleDuplicado, "Se parece por nombre o teléfono a otra ficha u otra fila: se crea como distinta.")));
    }

    private static IEnumerable<int> Variantes(string texto)
    {
        yield return string.GetHashCode(texto, StringComparison.Ordinal);
        for (var i = 0; i < texto.Length; i++)
        {
            yield return string.GetHashCode(string.Concat(texto.AsSpan(0, i), texto.AsSpan(i + 1)), StringComparison.Ordinal);
        }
    }
}
