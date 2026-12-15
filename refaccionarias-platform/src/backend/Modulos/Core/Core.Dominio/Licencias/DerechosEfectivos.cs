namespace Plataforma.Core.Dominio.Licencias;

/// <summary>Estado de un derecho (SPEC-SYN-004 §7). <see cref="PorIniciar"/>: su fecha <c>desde</c> no ha llegado.</summary>
public enum EstadoDeDerecho
{
    PorIniciar,
    Vigente,
    PorVencer,
    EnGracia,
    Vencido,
}

/// <summary>El lugar donde se quiere agregar algo o usar un módulo. Empresa y sucursal salen de la sesión, no del cliente.</summary>
public sealed record LugarDeLicencia(Guid OrganizacionId, Guid? EmpresaId, Guid? SucursalId);

/// <summary>
/// Un tope que aplica al lugar: la suma de los derechos activos del mismo código y alcance; nulo es sin tope. <see cref="SoloReponer"/>: el derecho
/// venció y solo se puede reponer (IT-685, D1), no crecer.
/// </summary>
public sealed record TopeAplicable(AlcanceDeDerecho Alcance, int? Tope, bool SoloReponer = false);

/// <summary>Si se puede agregar uno más y, si no, qué tope se alcanzó y cuántos hay.</summary>
public sealed record DecisionDeTope(bool Puede, AlcanceDeDerecho? Alcance, int? Tope, int? Usado, bool SoloReponer = false)
{
    public static readonly DecisionDeTope Si = new(true, null, null, null);
}

/// <summary>
/// Cálculo puro de los derechos efectivos (§5.1, §5.2 y §7). Sin licencia no hay límites (§9.2). Los días de aviso y las dependencias
/// entre módulos entran como dato: el código no pone valores de negocio ni conoce el giro.
/// </summary>
public sealed class DerechosEfectivos
{
    /// <summary>El código del tope de PCs (§5.3).</summary>
    public const string CodigoDePcs = "pcs";

    private readonly Licencia? _licencia;
    private readonly int _diasDeAviso;
    private readonly IReadOnlyDictionary<string, IReadOnlyCollection<string>> _requiere;
    private readonly Licencia? _anterior;

    /// <param name="licencia">La licencia instalada y verificada; nula: sin licencia.</param>
    /// <param name="diasDeAviso">Desde cuántos días antes de <c>hasta</c> el derecho está «por vencer» (parámetro).</param>
    /// <param name="requiere">Dependencias obligatorias directas de cada módulo (las de <c>core_modulo.requiere</c>).</param>
    /// <param name="anterior">
    /// La licencia sustituida más reciente que verifica (IT-599, D2). Rige para los derechos de <paramref name="licencia"/> que aún no empiezan: un tope o un
    /// módulo cuya vigencia está por iniciar no queda en 0 ni se apaga hasta su <c>desde</c>. Nula: lo que aún no empieza no se limita.
    /// </param>
    public DerechosEfectivos(Licencia? licencia, int diasDeAviso, IReadOnlyDictionary<string, IReadOnlyCollection<string>> requiere, Licencia? anterior = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(diasDeAviso);
        ArgumentNullException.ThrowIfNull(requiere);
        _licencia = licencia;
        _diasDeAviso = diasDeAviso;
        _requiere = requiere;
        _anterior = anterior;
    }

    public bool SinLicencia => _licencia is null;

    /// <summary>Estado de un derecho en la fecha efectiva de la licencia (la que da <see cref="TiempoDeLicencia"/>).</summary>
    public EstadoDeDerecho Estado(Derecho derecho, DateOnly hoy)
    {
        ArgumentNullException.ThrowIfNull(derecho);
        if (hoy < derecho.Desde)
        {
            return EstadoDeDerecho.PorIniciar;
        }

        if (derecho.Hasta is not { } hasta)
        {
            return EstadoDeDerecho.Vigente;
        }

        if (hoy <= hasta)
        {
            return hasta.DayNumber - hoy.DayNumber < _diasDeAviso ? EstadoDeDerecho.PorVencer : EstadoDeDerecho.Vigente;
        }

        return hoy.DayNumber - hasta.DayNumber <= derecho.GraciaDias ? EstadoDeDerecho.EnGracia : EstadoDeDerecho.Vencido;
    }

    /// <summary>Activo: vigente, por vencer o en gracia. Solo los activos cuentan para módulos y topes.</summary>
    public bool Activo(Derecho derecho, DateOnly hoy) =>
        Estado(derecho, hoy) is EstadoDeDerecho.Vigente or EstadoDeDerecho.PorVencer or EstadoDeDerecho.EnGracia;

    /// <summary>Cada derecho con su estado: puede vencer un módulo y seguir lo demás.</summary>
    public IReadOnlyList<(Derecho Derecho, EstadoDeDerecho Estado)> Estados(DateOnly hoy) =>
        _licencia is null ? [] : [.. _licencia.Derechos.Select(d => (d, Estado(d, hoy)))];

    /// <summary>
    /// Un módulo está contratado si basta un derecho activo que lo incluya en el lugar, directo o como dependencia obligatoria de otro
    /// contratado. Sin licencia, todo está permitido (§9.2).
    /// </summary>
    public bool ModuloContratado(string modulo, LugarDeLicencia lugar, DateOnly hoy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modulo);
        ArgumentNullException.ThrowIfNull(lugar);
        return _licencia is null || ModulosContratados(lugar, hoy).Contains(modulo);
    }

    /// <summary>Los módulos contratados en el lugar, con sus dependencias obligatorias (vacío sin licencia: no hay lista).</summary>
    public IReadOnlySet<string> ModulosContratados(LugarDeLicencia lugar, DateOnly hoy)
    {
        ArgumentNullException.ThrowIfNull(lugar);
        var resultado = new HashSet<string>(StringComparer.Ordinal);
        if (_licencia is null)
        {
            return resultado;
        }

        var deModulo = _licencia.Derechos.Where(d => d.Tipo == TipoDeDerecho.Modulo && Aplica(d.Alcance, lugar)).ToList();
        var pendientes = new Stack<string>(deModulo.Where(d => Activo(d, hoy)).Select(d => d.Codigo));

        // Un módulo cuyos derechos aún no empiezan (ninguno activo) sigue con lo que daba la licencia anterior hasta su «desde» (D2).
        foreach (var codigo in deModulo.GroupBy(d => d.Codigo, StringComparer.Ordinal)
            .Where(g => !g.Any(d => Activo(d, hoy)) && g.Any(d => Estado(d, hoy) == EstadoDeDerecho.PorIniciar))
            .Select(g => g.Key))
        {
            if (Anterior() is not { } anterior || anterior.ModuloContratado(codigo, lugar, hoy))
            {
                pendientes.Push(codigo);
            }
        }

        while (pendientes.TryPop(out var modulo))
        {
            if (resultado.Add(modulo) && _requiere.TryGetValue(modulo, out var requeridos))
            {
                foreach (var requerido in requeridos)
                {
                    pendientes.Push(requerido);
                }
            }
        }

        return resultado;
    }

    /// <summary>
    /// Los topes de un código que aplican al lugar, uno por alcance (organización, empresa, sucursal); hay que cumplirlos todos. Los del
    /// mismo alcance se suman y un nulo gana. Un alcance cuyos derechos ya no están activos queda en 0: no se agrega más, salvo reponer.
    /// Lo que no se menciona no se limita: sin derechos del código, la lista va vacía.
    /// </summary>
    public IReadOnlyList<TopeAplicable> Topes(string codigo, LugarDeLicencia lugar, DateOnly hoy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codigo);
        ArgumentNullException.ThrowIfNull(lugar);
        if (_licencia is null)
        {
            return [];
        }

        return [.. _licencia.Derechos
            .Where(d => d.Tipo == TipoDeDerecho.Limite && string.Equals(d.Codigo, codigo, StringComparison.Ordinal) && Aplica(d.Alcance, lugar))
            .GroupBy(d => d.Alcance)
            .Select(g => TopeDelGrupo(codigo, g.Key, [.. g], lugar, hoy))
            .OrderBy(t => t.Alcance.Nivel)];
    }

    // Sin derechos activos pero con alguno por iniciar, rige el tope de la licencia anterior para ese código y alcance; sin anterior, o si no lo
    // mencionaba, no se limita (D2). Un grupo sin activos ni por iniciar (todo vencido) queda en 0, salvo el de PCs (IT-685, D1, provisional):
    // conserva su suma marcada «solo reponer» (§4 principio 4, §7 «No, salvo reponer», CP-SYN-101). Una revocación (§9.6: la licencia llega con
    // derechos que ya estaban vencidos al emitirse) no admite reponer: queda en 0.
    private TopeAplicable TopeDelGrupo(string codigo, AlcanceDeDerecho alcance, IReadOnlyList<Derecho> grupo, LugarDeLicencia lugar, DateOnly hoy)
    {
        var activos = grupo.Where(d => Activo(d, hoy)).ToList();
        if (activos.Count == 0 && string.Equals(codigo, CodigoDePcs, StringComparison.Ordinal) && grupo.All(d => Estado(d, hoy) == EstadoDeDerecho.Vencido))
        {
            return grupo.Any(EmitidoVencido) ? new TopeAplicable(alcance, 0) : new TopeAplicable(alcance, Sumar(grupo), SoloReponer: true);
        }

        if (activos.Count > 0 || !grupo.Any(d => Estado(d, hoy) == EstadoDeDerecho.PorIniciar))
        {
            return new TopeAplicable(alcance, Sumar(activos));
        }

        return Anterior()?.Topes(codigo, lugar, hoy).FirstOrDefault(t => t.Alcance == alcance) ?? new TopeAplicable(alcance, null);
    }

    // Un derecho que ya había terminado su gracia el día en que se emitió su licencia: así llega una revocación (§9.6; IT-599, D4).
    private bool EmitidoVencido(Derecho derecho) =>
        derecho.Hasta is { } hasta && _licencia is { } licencia
        && hasta.AddDays(derecho.GraciaDias) < DateOnly.FromDateTime(licencia.EmitidaEn.UtcDateTime);

    private DerechosEfectivos? Anterior() => _anterior is null ? null : new DerechosEfectivos(_anterior, _diasDeAviso, _requiere);

    /// <summary>
    /// ¿Se puede agregar uno más? <paramref name="usado"/> da lo que hoy se cuenta en cada alcance (§5.3); nulo: en ese alcance no se agrega nada
    /// (lo que se agrega ya cuenta ahí) o no se puede contar, y ese tope no se aplica (IT-685). <paramref name="repone"/>: lo que se agrega sustituye a
    /// una PC revocada; un tope «solo reponer» lo exige además de no pasar la suma (D1).
    /// </summary>
    public DecisionDeTope PuedeAgregar(string codigo, LugarDeLicencia lugar, DateOnly hoy, Func<AlcanceDeDerecho, int?> usado, bool repone = false)
    {
        ArgumentNullException.ThrowIfNull(usado);
        foreach (var tope in Topes(codigo, lugar, hoy))
        {
            if (tope.Tope is { } maximo && usado(tope.Alcance) is { } cuenta && (cuenta >= maximo || (tope.SoloReponer && !repone)))
            {
                return new DecisionDeTope(false, tope.Alcance, maximo, cuenta, tope.SoloReponer);
            }
        }

        return DecisionDeTope.Si;
    }

    private static int? Sumar(IEnumerable<Derecho> activos)
    {
        var total = 0;
        foreach (var derecho in activos)
        {
            if (derecho.Valor is not { } valor)
            {
                return null;
            }

            total = checked(total + valor);
        }

        return total;
    }

    private static bool Aplica(AlcanceDeDerecho alcance, LugarDeLicencia lugar) => alcance.Nivel switch
    {
        NivelDeAlcance.Organizacion => alcance.Id == lugar.OrganizacionId,
        NivelDeAlcance.Empresa => alcance.Id == lugar.EmpresaId,
        NivelDeAlcance.Sucursal => alcance.Id == lugar.SucursalId,
        _ => false,
    };
}
