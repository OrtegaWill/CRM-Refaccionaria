using System.Data;
using System.Data.Common;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Cómo terminó <c>aplicar-recuperacion</c>.</summary>
public enum FinDeAplicacionDeRecuperacion
{
    /// <summary>Sin enlace vigente: nada que aplicar.</summary>
    SinEnlace,

    /// <summary>Todo lo pendiente quedó aplicado (o no había nada): salida 0.</summary>
    Limpia,

    /// <summary>Algún sobre quedó en revisión (o detenido detrás de uno): salida 1; lo demás se aplicó.</summary>
    ConRevision,

    /// <summary>Otra aplicación de la recuperación corre en este servidor.</summary>
    Ocupada,

    /// <summary>Habría que saltar folios y falta la confirmación o la firma de exactamente ese salto: salida 3; la serie no se mueve.</summary>
    FaltaConfirmarElSalto,
}

/// <summary>
/// Quién corre el salto de folios y por qué (Q-131). El comando no tiene sesión: el operador es el texto que se escribe. La confirmación sola no basta: el salto exige
/// además la firma previa de otra persona, dada en la sucursal (BR-CORE-004, DEC-346; IT-1324).
/// </summary>
public sealed record ConfirmacionDeSalto(string Operador, string Motivo)
{
    public const int TopeDelOperador = 100;

    public const int TopeDelMotivo = 500;
}

/// <summary>
/// La conexión que una corrida presta a un alcance hijo: mientras la tenga, <see cref="IConexionOperacion"/> de ese alcance es la de la corrida, con su transacción, y lo
/// demás (contextos de datos, unidades de trabajo) es nuevo. Así cada operación tiene su memoria propia aunque todas vayan en una transacción. Fuera de
/// <see cref="AplicacionDeLaRecuperacion"/> nadie presta: el alcance crea su conexión como siempre.
/// </summary>
public sealed class OperacionPrestada
{
    public IConexionOperacion? Actual { get; private set; }

    public void Prestar(IConexionOperacion operacion) => Actual = new SinCerrar(operacion);

    /// <summary>Quien la prestó la cierra: el alcance que la recibió no.</summary>
    private sealed class SinCerrar(IConexionOperacion duena) : IConexionOperacion
    {
        public DbConnection Conexion => duena.Conexion;

        public ContextoDeAuditoria Auditoria => duena.Auditoria;

        public DbTransaction? Transaccion => duena.Transaccion;

        public Guid? OperacionId => duena.OperacionId;

        public void Inscribir(IParticipanteDeOperacion participante) => duena.Inscribir(participante);

        public void PrepararReintento() => duena.PrepararReintento();

        public Task<TResultado> EjecutarAsync<TResultado>(Func<CancellationToken, Task<TResultado>> trabajo, CancellationToken cancelacion)
            where TResultado : Resultado => duena.EjecutarAsync(trabajo, cancelacion);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Folios que habría que saltar en una serie, con los dos extremos incluidos.</summary>
public sealed record SaltoPendiente(string TipoDocumento, long Desde, long Hasta);

/// <summary>
/// Un sobre que no se pudo restaurar: su tipo y el motivo (un código, nunca un mensaje de excepción ni datos del negocio). Los demás sobres de su operación, que se
/// revirtieron con él, van con <see cref="AplicacionDeLaRecuperacion.MotivoOperacion"/>.
/// </summary>
public sealed record SobreEnRevision(Guid Id, string Tipo, int Epoca, long Secuencia, string Motivo);

/// <summary>Sobres de un tipo que no se restaura a propósito: cuántos hay y la razón (<c>fiscal</c>, <c>nucleo</c> o <c>informativo</c>).</summary>
public sealed record SobresNoRestaurados(string Tipo, int Cuantos, string Razon);

/// <summary>
/// Resultado de <c>aplicar-recuperacion</c>, contado en sobres. <see cref="Detenidos"/> son los de operaciones que no se intentaron por compartir agregado con una
/// detenida antes; <see cref="FoliosSaltados"/> son los folios sin usar que quedan registrados en las series que esta corrida movió. <see cref="NoRestaurados"/>, por tipo, no cuenta como revisión ni cambia cómo terminó.
/// <see cref="SaltosPendientes"/> solo trae algo cuando terminó en <see cref="FinDeAplicacionDeRecuperacion.FaltaConfirmarElSalto"/>;
/// <see cref="SaltoYaFirmado"/> dice entonces que ese mismo salto ya está firmado y solo falta correr con la opción.
/// </summary>
public sealed record ResultadoDeAplicacionDeRecuperacion(
    FinDeAplicacionDeRecuperacion Fin, int Aplicados, int Detenidos, long FoliosSaltados, IReadOnlyList<SobreEnRevision> EnRevision,
    IReadOnlyList<SobresNoRestaurados> NoRestaurados)
{
    public IReadOnlyList<SaltoPendiente> SaltosPendientes { get; init; } = [];

    public bool SaltoYaFirmado { get; init; }
}

/// <summary>Un rango de folios, con los dos extremos incluidos.</summary>
internal sealed record RangoDeFolios(long Desde, long Hasta);

/// <summary>
/// En la sucursal: aplica lo que <c>recuperar-del-central</c> guardó en <c>syn_bandeja_entrada</c> (SPEC-SYN-002 §8.9 y su enmienda DEC-304; IT-912, R6).
/// Toma los sobres <c>recibido</c> (y los que quedaron <c>enRevision</c>, que se reintentan) de épocas anteriores a la vigente, en orden (época, secuencia).
/// La unidad es la operación, como en el central (<see cref="AplicarPendientes"/>): todos los sobres con el mismo <c>operacion_id</c> (sin él, cada sobre) se restauran
/// en UNA transacción, con el <see cref="IRestauradorDeEvento"/> de cada tipo: o quedan todas sus filas, sus series y sus marcas <c>aplicado</c>, o nada. Cada operación
/// corre en un alcance propio, con la bandeja de salida apagada (<see cref="AplicacionEnCurso"/>): nada de lo restaurado sale hacia el central y lo que un restaurador
/// fallido dejó en memoria no llega a la siguiente. Un bloqueo mutuo o una espera agotada de MySQL repite la operación completa (<see cref="ReintentoDeOperacion"/>).
/// Sin restaurador, versión sin conversor, referencia que falta, sobre dañado o error: la operación se revierte, queda <c>enRevision</c> con su motivo y se sigue. Una
/// operación detenida detiene a las siguientes que comparten alguna clave (agregado), y estas a las suyas; las de otros agregados se aplican.
/// Lo fiscal (DEC-310), lo del núcleo y los tipos informativos (DEC-299) no se restauran a propósito mientras no tengan restaurador: se avisan por tipo, no detienen a su
/// operación ni cuentan como revisión, y siguen <c>recibido</c> para cuando lo haya. Cualquier otro tipo sin restaurador sí es una revisión.
/// Folios (DEC-308): lo que la operación había usado avanza la serie a ese número más <see cref="SaltoDeFolios"/> (<see cref="IFolios.AvanzarHastaAsync"/> nunca
/// retrocede). Toda la corrida va en una sola transacción, con un punto de retorno y un alcance por operación (<see cref="OperacionPrestada"/>). Ningún folio se salta
/// sin firma previa (BR-CORE-004, DEC-346; IT-1324): se confirma solo si no saltó ninguna serie, o si vino <see cref="ConfirmacionDeSalto"/> y los saltos son
/// exactamente los de la propuesta firmada de la época vigente, que se gasta en esa misma transacción. Si no, se revierte entera y, en otra transacción y con el mismo
/// candado, queda propuesto el salto. En la misma transacción del avance se escribe el asiento <c>enlace</c>/<c>folios_saltados_restauracion</c>. Ese asiento trae la lista completa y vigente de los
/// folios no usados de la serie (<c>rangos</c>) y sustituye al anterior: un folio que se creía sin usar y aparece en una operación posterior sale de la lista. Vale el de
/// mayor <c>maximoRecuperado</c>. El salto es constante: el mecanismo de parámetros de CORE no lo admite por empresa sin migración (decisión menor A de la ficha).
/// Orden de bloqueos: candado de la recuperación → propuesta del salto → sobres de la operación → filas de los módulos → series, por tipo de documento → bitácora.
/// </summary>
public sealed class AplicacionDeLaRecuperacion(
    IConexionOperacion operacion, IConsultaDeHistorial historial, ICandadoPorClave candado, IServiceScopeFactory alcances, IEventos eventos, IReloj reloj)
{
    public const string Candado = "syn.aplicacion_recuperacion";

    public const string AccionDeBitacora = "recuperacion_aplicada";

    public const string AccionDeRevision = "recuperacion_en_revision";

    public const string AccionDeFoliosSaltados = "folios_saltados_restauracion";

    /// <summary>Folios que se saltan por serie tras lo recuperado (DEC-308).</summary>
    public const int SaltoDeFolios = 100;

    public const string MotivoSinRestaurador = "sinRestaurador";
    public const string MotivoVersion = "version";
    public const string MotivoFalta = "falta";
    public const string MotivoOtraEmpresa = "otraEmpresa";
    public const string MotivoError = "error";
    public const string MotivoSerie = "serie";

    /// <summary>El sobre estaba bien, pero otro de su operación no se pudo restaurar.</summary>
    public const string MotivoOperacion = "operacion";

    public const string RazonFiscal = "fiscal";
    public const string RazonNucleo = "nucleo";
    public const string RazonInformativo = "informativo";
    public const string RazonPc = "pc";
    public const string RazonSaltoDeFolios = "saltoDeFolios";

    private const string NombreDeLaOperacion = "syn.aplicacion_recuperacion";

    private const int TopeDeConversiones = 100;

    /// <summary>Los informativos de DEC-299, los del código: la configuración no puede callar un tipo que sí debería restaurarse.</summary>
    private static readonly HashSet<string> Informativos = [.. new OpcionesDeAplicacion().TiposInformativos];

    /// <summary>Registro de PCs de la sucursal (decisión del coordinador, 2026-12-30): literales, para que otro tipo <c>syn.pc.*</c> siga siendo una revisión.</summary>
    private static readonly HashSet<string> DePcs = new(["syn.pc.actualizada", "syn.pc.rechazada"], StringComparer.Ordinal);

    /// <summary>Lo que se hizo con la firma de un salto anterior no se restaura (IT-1324): literales, como los de PCs.</summary>
    private static readonly HashSet<string> DeSaltoDeFolios = new(
        ["syn.salto_folios.propuesto", "syn.salto_folios.firmado", "syn.salto_folios.usado", "syn.salto_folios.sustituido"], StringComparer.Ordinal);

    private static readonly string[] Pendientes = [ReglasDeAplicacion.Recibido, ReglasDeAplicacion.EnRevision];

    private sealed record Enlace(Guid Id, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, int Epoca);

    /// <summary>Por qué no se restauró la operación: el sobre que lo causó, el código y un detalle sin datos del negocio.</summary>
    private sealed record Desenlace(SobreDeEvento Sobre, string Motivo, string? Detalle);

    private sealed record Preparado(SobreDeEvento Sobre, IRestauradorDeEvento? Restaurador, IReadOnlyList<ReferenciaDeEvento> Claves, Desenlace? Desenlace);

    /// <summary>Un avance que brincó folios: el siguiente que tenía la serie, el máximo recuperado y el siguiente que quedó.</summary>
    private sealed record Avance(long Antes, long Maximo, long Despues);

    /// <summary>Cómo quedó un intento: aplicada (sin desenlace ni detención), en revisión (con desenlace) o detenida detrás de otra.</summary>
    private sealed record Intento(IReadOnlyList<SobreDeEvento> Sobres, HashSet<ReferenciaDeEvento> Claves, bool Detenida, Desenlace? Desenlace, Dictionary<string, IReadOnlyList<RangoDeFolios>> Saltados,
        IReadOnlyList<SobreDeEvento> NoRestaurados)
    {
        /// <summary>Las series en las que esta operación brincó folios.</summary>
        public Dictionary<string, Avance> Saltos { get; } = new(StringComparer.Ordinal);

        public static Intento Vacio { get; } = new([], [], false, null, [], []);
    }

    /// <param name="confirmacion">Sin ella no se salta ningún folio; con ella y la firma van el operador y el motivo, obligatorios, a cada asiento de folios saltados.</param>
    /// <param name="cancelacion">Cancelación de la corrida.</param>
    public async Task<ResultadoDeAplicacionDeRecuperacion> EjecutarAsync(ConfirmacionDeSalto? confirmacion, CancellationToken cancelacion)
    {
        if (confirmacion is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(confirmacion.Operador);
            ArgumentException.ThrowIfNullOrWhiteSpace(confirmacion.Motivo);
        }

        var sql = new ComandosSql(operacion);
        var enlace = await sql.PrimeroAsync(
            "SELECT id, organizacion_id, empresa_id, sucursal_id, epoca FROM syn_enlace WHERE vigente = 1",
            l => new Enlace(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetInt32(4)), cancelacion);
        if (enlace is null)
        {
            return new ResultadoDeAplicacionDeRecuperacion(FinDeAplicacionDeRecuperacion.SinEnlace, 0, 0, 0, [], []);
        }

        return await candado.EnExclusivaAsync(
            Candado, enlace.SucursalId.ToString(), ct => AplicarYProponerAsync(sql, enlace, confirmacion, ct),
            new ResultadoDeAplicacionDeRecuperacion(FinDeAplicacionDeRecuperacion.Ocupada, 0, 0, 0, [], []), cancelacion);
    }

    /// <summary>La corrida y, si se revirtió porque el salto no está firmado, la propuesta en una transacción aparte: dentro de la revertida no quedaría.</summary>
    private async Task<ResultadoDeAplicacionDeRecuperacion> AplicarYProponerAsync(ComandosSql sql, Enlace enlace, ConfirmacionDeSalto? confirmacion, CancellationToken cancelacion)
    {
        var resultado = await AplicarEnUnaSolaAsync(sql, enlace, confirmacion, cancelacion);
        if (resultado.Fin != FinDeAplicacionDeRecuperacion.FaltaConfirmarElSalto)
        {
            return resultado;
        }

        var firmado = false;
        await EscribirAsync(
            async ct => firmado = await PropuestasDeSalto.ProponerAsync(
                sql, eventos, enlace.EmpresaId, enlace.SucursalId, enlace.Id, enlace.Epoca, resultado.SaltosPendientes, reloj.Ahora, ct),
            cancelacion);
        return resultado with { SaltoYaFirmado = firmado };
    }

    private async Task<ResultadoDeAplicacionDeRecuperacion> AplicarAsync(
        ComandosSql sql, Enlace enlace, ConfirmacionDeSalto? confirmacion, PropuestaFirmada? firmada, CancellationToken cancelacion)
    {
        // El lugar de una operación es el de su primer sobre en orden (época, secuencia): Distinct conserva la primera aparición.
        var operaciones = (await sql.ListarAsync(
            "SELECT COALESCE(operacion_id, id) FROM syn_bandeja_entrada WHERE sucursal_id = @s AND empresa_id = @e AND epoca < @vigente AND estado IN (@recibido, @revision) ORDER BY epoca, secuencia",
            l => l.GetGuid(0), cancelacion, ("@s", enlace.SucursalId), ("@e", enlace.EmpresaId), ("@vigente", enlace.Epoca),
            ("@recibido", ReglasDeAplicacion.Recibido), ("@revision", ReglasDeAplicacion.EnRevision))).Distinct().ToList();

        var bloqueadas = new HashSet<ReferenciaDeEvento>();
        var enRevision = new List<SobreEnRevision>();
        var saltos = new SortedDictionary<string, Avance>(StringComparer.Ordinal);
        var saltados = new Dictionary<string, IReadOnlyList<RangoDeFolios>>(StringComparer.Ordinal);
        var omitidos = new List<SobreDeEvento>();
        var vigentes = operaciones.Count == 0 ? [] : await LeerSaltadosAsync(enlace, cancelacion);
        int aplicados = 0, detenidos = 0;
        foreach (var clave in operaciones)
        {
            var intento = await IntentarAsync(enlace, clave, bloqueadas, vigentes, confirmacion, firmada?.AutorizacionId, cancelacion);
            omitidos.AddRange(intento.NoRestaurados);
            if (intento.Detenida)
            {
                // También detiene a las que vienen detrás: lo suyo no se aplicó (§8.3 punto 5, como en el central).
                bloqueadas.UnionWith(intento.Claves);
                detenidos += intento.Sobres.Count;
            }
            else if (intento.Desenlace is { } d)
            {
                bloqueadas.UnionWith(intento.Claves);
                await MarcarEnRevisionAsync(sql, enlace, clave, intento.Sobres, d, cancelacion);
                enRevision.AddRange(intento.Sobres.Select(s => new SobreEnRevision(s.Id, s.Tipo, s.Epoca, s.Secuencia, s.Id == d.Sobre.Id ? d.Motivo : MotivoOperacion)));
            }
            else
            {
                aplicados += intento.Sobres.Count;
                foreach (var (tipo, rangos) in intento.Saltados)
                {
                    saltados[tipo] = vigentes[tipo] = rangos;
                }

                foreach (var (tipo, salto) in intento.Saltos)
                {
                    saltos[tipo] = saltos.TryGetValue(tipo, out var previo) ? new Avance(previo.Antes, Math.Max(previo.Maximo, salto.Maximo), salto.Despues) : salto;
                }
            }
        }

        if (saltos.Count > 0)
        {
            List<SaltoPendiente> porSaltar = [.. saltos.Select(s => new SaltoPendiente(s.Key, Math.Max(s.Value.Antes, s.Value.Maximo + 1), s.Value.Despues - 1))];

            // Solo exactamente lo firmado: las mismas series con los mismos rangos.
            if (confirmacion is null || firmada is null || !firmada.Series.SequenceEqual(porSaltar))
            {
                // Nada de lo anterior queda: AplicarEnUnaSolaAsync revierte la transacción de la corrida.
                return new ResultadoDeAplicacionDeRecuperacion(FinDeAplicacionDeRecuperacion.FaltaConfirmarElSalto, 0, 0, 0, [], []) { SaltosPendientes = porSaltar };
            }

            await PropuestasDeSalto.UsarAsync(sql, eventos, enlace.EmpresaId, enlace.SucursalId, firmada.Id, confirmacion, reloj.Ahora, cancelacion);
        }
        else if (enRevision.Count + detenidos == 0)
        {
            // Todo entró sin saltar nada: ya no hay salto que firmar.
            await PropuestasDeSalto.CerrarAbiertasAsync(sql, eventos, enlace.EmpresaId, enlace.SucursalId, reloj.Ahora, cancelacion);
        }

        var folios = saltados.Values.SelectMany(r => r).Sum(r => r.Hasta - r.Desde + 1);
        if (operaciones.Count > 0)
        {
            await RegistrarAsync(enlace, aplicados, detenidos, enRevision.Count, folios, omitidos.Count, cancelacion);
        }

        var fin = enRevision.Count + detenidos > 0 ? FinDeAplicacionDeRecuperacion.ConRevision
            : FinDeAplicacionDeRecuperacion.Limpia;
        return new ResultadoDeAplicacionDeRecuperacion(
            fin, aplicados, detenidos, folios, enRevision,
            [.. omitidos.GroupBy(s => s.Tipo, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new SobresNoRestaurados(g.Key, g.Count(), RazonDeNoRestaurar(g.Key)!))]);
    }

    /// <summary>
    /// La corrida completa en una sola transacción, que se confirma únicamente si ninguna serie saltó o si saltó exactamente lo firmado. No hay ensayo aparte que pueda
    /// equivocarse: lo que se mira es lo que se confirma, y revertir revierte todo, también las revisiones y la bitácora. La firma se bloquea antes que nada.
    /// </summary>
    private async Task<ResultadoDeAplicacionDeRecuperacion> AplicarEnUnaSolaAsync(ComandosSql sql, Enlace enlace, ConfirmacionDeSalto? confirmacion, CancellationToken cancelacion)
    {
        ResultadoDeAplicacionDeRecuperacion? resultado = null;
        _ = await ReintentoDeOperacion.EjecutarAsync(
            operacion, NombreDeLaOperacion,
            (_, c) => operacion.EjecutarAsync(
                async ct =>
                {
                    var firmada = confirmacion is null ? null
                        : await PropuestasDeSalto.FirmadaAsync(sql, enlace.EmpresaId, enlace.SucursalId, enlace.Id, enlace.Epoca, ct);
                    resultado = await AplicarAsync(sql, enlace, confirmacion, firmada, ct);
                    return resultado.Fin == FinDeAplicacionDeRecuperacion.FaltaConfirmarElSalto ? Resultado.Fallo(ErroresSincronizacion.OperacionDetenida()) : Resultado.Correcto();
                },
                c),
            null, cancelacion);
        return resultado!;
    }

    /// <summary>Los sobres pendientes de una operación: los que se restauran, ya preparados, y los que a propósito no.</summary>
    private static async Task<(List<SobreDeEvento> Sobres, List<SobreDeEvento> NoRestaurados, List<Preparado> Preparados)> PrepararOperacionAsync(
        ComandosSql sql, Enlace enlace, Guid clave, List<IRestauradorDeEvento> restauradores, List<IConversorDeEvento> conversores, CancellationToken ct)
    {
        var todos = await AplicarPendientes.LeerEventosAsync(sql, enlace.SucursalId, clave, Pendientes, true, ct);
        var omitidos = todos.Where(s => EsDelEnlace(enlace, s) && RazonDeNoRestaurar(s.Tipo) is not null && !restauradores.Exists(r => r.Tipos.Contains(s.Tipo, StringComparer.Ordinal))).ToList();
        var sobres = todos.Except(omitidos).ToList();

        // Todo se prepara antes de escribir: las claves de la operación son las de todos sus sobres, también si uno no se puede restaurar.
        return (sobres, omitidos, sobres.Select(s => Preparar(enlace, s, restauradores, conversores)).ToList());
    }

    /// <summary>Restaura los sobres de la operación, en orden, hasta el primero que no se pueda; anota los folios que habían usado.</summary>
    private static async Task<Desenlace?> RestaurarTodosAsync(
        IConexionOperacion conexion, List<Preparado> preparados, SortedDictionary<string, (long Numero, SobreDeEvento Sobre)> maximos, CancellationToken ct)
    {
        var desenlace = preparados.Select(p => p.Desenlace).FirstOrDefault(d => d is not null);
        foreach (var preparado in preparados)
        {
            desenlace ??= await RestaurarAsync(conexion, preparado, maximos, ct);
        }

        return desenlace;
    }

    /// <summary>
    /// Una operación, en un alcance propio sobre la conexión y la transacción de la corrida: restaura todos sus sobres, avanza las series con su asiento y los marca
    /// aplicados; si algo falla, vuelve al punto de retorno que se pone al empezarla y regresa por qué.
    /// </summary>
    private async Task<Intento> IntentarAsync(
        Enlace enlace, Guid clave, HashSet<ReferenciaDeEvento> bloqueadas, Dictionary<string, IReadOnlyList<RangoDeFolios>> vigentes, ConfirmacionDeSalto? confirmacion,
        Guid? autorizacionId, CancellationToken cancelacion)
    {
        await using var alcance = alcances.CreateAsyncScope();
        var proveedor = alcance.ServiceProvider;
        // Antes de pedir nada más al alcance: todo lo suyo, contextos de datos incluidos, se monta sobre esta conexión.
        proveedor.GetRequiredService<OperacionPrestada>().Prestar(operacion);

        // Lo restaurado no vuelve a salir (§7.2: sin eco).
        proveedor.GetRequiredService<AplicacionEnCurso>().Activa = true;
        var conexion = proveedor.GetRequiredService<IConexionOperacion>();
        if (!ReferenceEquals(conexion.Conexion, operacion.Conexion))
        {
            throw new InvalidOperationException("El alcance de la operación no usa la conexión de la corrida: revertirla no revertiría lo suyo.");
        }

        var auditoria = conexion.Auditoria.Copiar();
        var folios = proveedor.GetRequiredService<IFolios>();
        List<IRestauradorDeEvento> restauradores = [.. proveedor.GetServices<IRestauradorDeEvento>()];
        List<IConversorDeEvento> conversores = [.. proveedor.GetServices<IConversorDeEvento>()];
        var sql = new ComandosSql(conexion);
        var intento = Intento.Vacio;
        _ = await sql.EjecutarAsync("SAVEPOINT syn_operacion", cancelacion);

        var resultado = await ReintentoDeOperacion.EjecutarAsync(
            conexion, NombreDeLaOperacion,
            (_, c) => conexion.EjecutarAsync(
                async ct =>
                {
                    intento = Intento.Vacio;
                    var (sobres, omitidos, preparados) = await PrepararOperacionAsync(sql, enlace, clave, restauradores, conversores, ct);
                    intento = intento with { NoRestaurados = omitidos };
                    if (sobres.Count == 0)
                    {
                        return Resultado.Correcto();
                    }

                    HashSet<ReferenciaDeEvento> claves = [.. preparados.SelectMany(p => p.Claves)];
                    intento = new Intento(sobres, claves, claves.Overlaps(bloqueadas), null, new(StringComparer.Ordinal), omitidos);
                    if (intento.Detenida)
                    {
                        return Resultado.Correcto();
                    }

                    var maximos = new SortedDictionary<string, (long Numero, SobreDeEvento Sobre)>(StringComparer.Ordinal);
                    var desenlace = await RestaurarTodosAsync(conexion, preparados, maximos, ct);
                    foreach (var (tipo, maximo) in maximos)
                    {
                        if (desenlace is null)
                        {
                            desenlace = await AvanzarSerieAsync(
                                conexion, folios, enlace, tipo, maximo.Numero, maximo.Sobre, vigentes.GetValueOrDefault(tipo) ?? [], intento, confirmacion, autorizacionId, ct);
                        }
                    }

                    if (desenlace is not null)
                    {
                        intento = intento with { Desenlace = desenlace };
                        return Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                    }

                    foreach (var sobre in sobres)
                    {
                        _ = await sql.EjecutarAsync(
                            "UPDATE syn_bandeja_entrada SET estado = @aplicado, aplicado_en = @ahora WHERE id = @id AND sucursal_id = @s",
                            ct, ("@aplicado", ReglasDeAplicacion.Aplicado), ("@ahora", reloj.Ahora), ("@id", sobre.Id), ("@s", enlace.SucursalId));
                    }

                    return Resultado.Correcto();
                },
                c),
            null, cancelacion);
        if (!resultado.EsCorrecto)
        {
            _ = await sql.EjecutarAsync("ROLLBACK TO SAVEPOINT syn_operacion", cancelacion);
        }

        // Cada operación empieza con la auditoría limpia; la conexión, y con ella la auditoría, se comparte.
        conexion.Auditoria.Restaurar(auditoria);

        return intento;
    }

    private static bool EsDelEnlace(Enlace enlace, SobreDeEvento sobre) =>
        sobre.OrganizacionId == enlace.OrganizacionId && sobre.EmpresaId == enlace.EmpresaId && sobre.SucursalId == enlace.SucursalId;

    /// <summary>Por qué un tipo sin restaurador no se restaura a propósito; nulo si debería tenerlo.</summary>
    private static string? RazonDeNoRestaurar(string tipo) =>
        tipo.StartsWith("fis.", StringComparison.Ordinal) ? RazonFiscal
        : tipo.StartsWith("core.", StringComparison.Ordinal) ? RazonNucleo
        : Informativos.Contains(tipo) ? RazonInformativo
        : DePcs.Contains(tipo) ? RazonPc
        : DeSaltoDeFolios.Contains(tipo) ? RazonSaltoDeFolios
        : null;

    /// <summary>
    /// El sobre en una versión que su restaurador sabe restaurar, con sus claves, o el motivo por el que no se puede. Un cuerpo dañado hace fallar al conversor o a las
    /// claves: es un error de este sobre, no de la corrida. Sin conversor de versión, las claves se piden igual con el cuerpo que hay, para detener lo que venga detrás.
    /// </summary>
    private static Preparado Preparar(Enlace enlace, SobreDeEvento sobre, List<IRestauradorDeEvento> restauradores, List<IConversorDeEvento> conversores)
    {
        if (!EsDelEnlace(enlace, sobre))
        {
            return new Preparado(sobre, null, [], new Desenlace(sobre, MotivoOtraEmpresa, null));
        }

        var restaurador = restauradores.FirstOrDefault(r => r.Tipos.Contains(sobre.Tipo, StringComparer.Ordinal));
        if (restaurador is null)
        {
            return new Preparado(sobre, null, [], new Desenlace(sobre, MotivoSinRestaurador, null));
        }

        var actual = sobre;
        Desenlace? desenlace = null;
        try
        {
            for (var paso = 0; !restaurador.Versiones.Contains(actual.Version); paso++)
            {
                var conversor = conversores.FirstOrDefault(c => c.Tipo == actual.Tipo && c.DeVersion == actual.Version);
                if (conversor is null || paso >= TopeDeConversiones)
                {
                    desenlace = new Desenlace(sobre, MotivoVersion, null);
                    break;
                }

                actual = actual with { Version = actual.Version + 1, Datos = conversor.Convertir(actual.Datos) };
            }

            desenlace ??= TopeDeFilas.Excede(actual.Datos) is null ? null : new Desenlace(sobre, MotivoError, TopeDeFilas.Codigo);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            desenlace = new Desenlace(sobre, MotivoError, ex.GetType().Name);
        }

        IReadOnlyList<ReferenciaDeEvento> claves = [];
        try
        {
            claves = [.. restaurador.Claves(actual)];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            desenlace ??= new Desenlace(sobre, MotivoError, ex.GetType().Name);
        }

        return new Preparado(actual, restaurador, claves, desenlace);
    }

    /// <summary>Restaura un sobre dentro de la transacción de su operación y anota los folios que había usado. Nulo si se restauró.</summary>
    private static async Task<Desenlace?> RestaurarAsync(
        IConexionOperacion conexion, Preparado preparado, SortedDictionary<string, (long Numero, SobreDeEvento Sobre)> maximos, CancellationToken ct)
    {
        var sobre = preparado.Sobre;
        ResultadoDeRestauracion resultado;
        try
        {
            resultado = await preparado.Restaurador!.RestaurarAsync(sobre, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !ErroresDeBloqueo.Es(ex) && conexion.Conexion.State == ConnectionState.Open && ex is not DbException { IsTransient: true })
        {
            // El detalle es el tipo de la excepción, no su mensaje: podría citar datos del negocio o la cadena de conexión.
            resultado = ResultadoDeRestauracion.Error(ex.GetType().Name);
        }

        if (resultado.Tipo != TipoDeAplicacion.Aplicado)
        {
            var motivo = resultado.Tipo switch { TipoDeAplicacion.Falta => MotivoFalta, TipoDeAplicacion.OtraEmpresa => MotivoOtraEmpresa, _ => MotivoError };
            return new Desenlace(sobre, motivo, resultado.Referencia is { } r ? r.Tipo : resultado.Detalle);
        }

        foreach (var f in resultado.Folios)
        {
            if (string.IsNullOrWhiteSpace(f.TipoDocumento) || f.Numero is < 1 or > long.MaxValue - SaltoDeFolios - 1)
            {
                return new Desenlace(sobre, MotivoSerie, null);
            }

            if (!maximos.TryGetValue(f.TipoDocumento, out var anterior) || f.Numero > anterior.Numero)
            {
                maximos[f.TipoDocumento] = (f.Numero, sobre);
            }
        }

        return null;
    }

    /// <summary>
    /// Avanza la serie al máximo de la operación más el salto y, si cambia lo que se sabe sin usar, escribe su asiento en la misma transacción (DEC-308). Si el avance brinca
    /// folios, el asiento dice cuáles, quién lo corrió y por qué (la hora es la del asiento) y lleva la autorización firmada. El salto se anota en
    /// <see cref="Intento.Saltos"/>: al final se compara con lo firmado y, si no es eso, la corrida completa se revierte.
    /// </summary>
    private async Task<Desenlace?> AvanzarSerieAsync(
        IConexionOperacion conexion, IFolios folios, Enlace enlace, string tipo, long maximo, SobreDeEvento sobre, IReadOnlyList<RangoDeFolios> previos,
        Intento intento, ConfirmacionDeSalto? confirmacion, Guid? autorizacionId, CancellationToken ct)
    {
        // Con 0 no avanza nada: bloquea la serie y devuelve su siguiente vigente (lo que ya se vendió queda por debajo).
        var antes = await folios.AvanzarHastaAsync(enlace.SucursalId, tipo, 0, ct);
        var despues = antes.EsCorrecto ? await folios.AvanzarHastaAsync(enlace.SucursalId, tipo, maximo + SaltoDeFolios, ct) : antes;
        if (!despues.EsCorrecto)
        {
            return new Desenlace(sobre, MotivoSerie, tipo);
        }

        // Folios que este avance brinca: desde el siguiente que había (o el que sigue al recuperado) hasta antes del nuevo.
        var primero = Math.Max(antes.Valor, maximo + 1);
        var salta = despues.Valor > primero;
        if (salta)
        {
            intento.Saltos[tipo] = new Avance(antes.Valor, maximo, despues.Valor);
        }

        var vigentes = Saltados(previos, antes.Valor, despues.Valor, maximo);
        if (vigentes.SequenceEqual(previos))
        {
            return null;
        }

        intento.Saltados[tipo] = vigentes;
        var asiento = new Dictionary<string, object?>
        {
            ["tipoDocumento"] = tipo,
            ["maximoRecuperado"] = maximo,
            ["rangos"] = vigentes.Select(r => new Dictionary<string, object?> { ["desde"] = r.Desde, ["hasta"] = r.Hasta }).ToList(),
            ["sustituyeAlAnterior"] = previos.Count > 0,
            ["motivo"] = "no usados por restauración",
        };
        if (salta)
        {
            asiento["saltoDesde"] = primero;
            asiento["saltoHasta"] = despues.Valor - 1;
            asiento["operador"] = confirmacion?.Operador;
            asiento["motivoDelOperador"] = confirmacion?.Motivo;
        }

        await EscritorDeBitacora.EscribirAsync(
            conexion, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, AccionDeFoliosSaltados, null, EscritorDeBitacora.Serializar(asiento),
            null, null, salta ? autorizacionId : null, ct, enlace.EmpresaId, enlace.SucursalId, reloj.Ahora);
        return null;
    }

    /// <summary>
    /// Los folios sin usar que quedan en la serie: de los que se tenían, los mayores que el máximo recuperado (hasta ahí hubo folios emitidos, aunque no todos se hayan
    /// recuperado), más los que este avance brincó. Lo que la sucursal vendió después de restaurar está por debajo de <paramref name="antes"/> y no entra.
    /// </summary>
    private static List<RangoDeFolios> Saltados(IReadOnlyList<RangoDeFolios> previos, long antes, long despues, long maximo)
    {
        var rangos = previos.Where(r => r.Hasta > maximo).Select(r => r with { Desde = Math.Max(r.Desde, maximo + 1) }).ToList();
        var desde = Math.Max(antes, maximo + 1);
        if (despues <= desde)
        {
            return rangos;
        }

        if (rangos.Count > 0 && rangos[^1].Hasta == desde - 1)
        {
            rangos[^1] = rangos[^1] with { Hasta = despues - 1 };
        }
        else
        {
            rangos.Add(new RangoDeFolios(desde, despues - 1));
        }

        return rangos;
    }

    /// <summary>
    /// Los rangos del asiento vigente de cada serie, de la bitácora del enlace por el contrato de CORE. Basta leerlos al empezar: solo esta corrida, que tiene el candado,
    /// escribe otros. El vigente es el de mayor máximo recuperado, no el de fecha más reciente: solo se escribe otro cuando el máximo crece, y así no depende del reloj.
    /// </summary>
    private async Task<Dictionary<string, IReadOnlyList<RangoDeFolios>>> LeerSaltadosAsync(Enlace enlace, CancellationToken cancelacion)
    {
        const int PorPagina = 200;
        var asientos = new List<JsonElement>();
        for (var saltar = 0; ; saltar += PorPagina)
        {
            var (registros, total) = await historial.ListarAsync(enlace.EmpresaId, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, null, null, saltar, PorPagina, cancelacion);
            asientos.AddRange(registros.Where(r => r.Accion == AccionDeFoliosSaltados && r.ValoresNuevos is not null).Select(r => r.ValoresNuevos!.Value));
            if (registros.Count == 0 || saltar + registros.Count >= total)
            {
                break;
            }
        }

        return asientos.GroupBy(a => a.GetProperty("tipoDocumento").GetString()!, StringComparer.Ordinal).ToDictionary(
            g => g.Key,
            g => (IReadOnlyList<RangoDeFolios>)[.. g.MaxBy(a => a.GetProperty("maximoRecuperado").GetInt64()).GetProperty("rangos").EnumerateArray()
                .Select(r => new RangoDeFolios(r.GetProperty("desde").GetInt64(), r.GetProperty("hasta").GetInt64()))],
            StringComparer.Ordinal);
    }

    /// <summary>Todos los sobres de la operación quedan <c>enRevision</c> (su transacción ya se revirtió) y se anota por qué, sin datos del negocio.</summary>
    private Task MarcarEnRevisionAsync(ComandosSql sql, Enlace enlace, Guid clave, IReadOnlyList<SobreDeEvento> sobres, Desenlace desenlace, CancellationToken cancelacion) =>
        EscribirAsync(
            async ct =>
            {
                foreach (var sobre in sobres)
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_bandeja_entrada SET estado = @revision WHERE id = @id AND sucursal_id = @s AND estado IN (@recibido, @revision)",
                        ct, ("@revision", ReglasDeAplicacion.EnRevision), ("@id", sobre.Id), ("@s", enlace.SucursalId), ("@recibido", ReglasDeAplicacion.Recibido));
                }

                await EscritorDeBitacora.EscribirAsync(
                    operacion, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, AccionDeRevision, null,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                    {
                        ["operacionId"] = clave,
                        ["sobres"] = sobres.Count,
                        ["sobreId"] = desenlace.Sobre.Id,
                        ["tipo"] = desenlace.Sobre.Tipo,
                        ["epoca"] = desenlace.Sobre.Epoca,
                        ["secuencia"] = desenlace.Sobre.Secuencia,
                        ["motivo"] = desenlace.Motivo,
                        ["detalle"] = desenlace.Detalle,
                    }),
                    null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, reloj.Ahora);
            },
            cancelacion);

    /// <summary>Bitácora de la corrida: los totales. Los folios saltados ya quedaron con cada avance de su serie.</summary>
    private Task RegistrarAsync(Enlace enlace, int aplicados, int detenidos, int enRevision, long foliosSaltados, int noRestaurados, CancellationToken cancelacion) =>
        EscribirAsync(
            ct => EscritorDeBitacora.EscribirAsync(
                operacion, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, AccionDeBitacora, null,
                EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                {
                    ["aplicados"] = aplicados,
                    ["enRevision"] = enRevision,
                    ["detenidos"] = detenidos,
                    ["foliosSaltados"] = foliosSaltados,
                    ["noRestauradosAProposito"] = noRestaurados,
                }),
                null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, reloj.Ahora),
            cancelacion);

    private async Task EscribirAsync(Func<CancellationToken, Task> trabajo, CancellationToken cancelacion) =>
        _ = await ReintentoDeOperacion.EjecutarAsync(
            operacion, NombreDeLaOperacion,
            (_, c) => operacion.EjecutarAsync(
                async ct =>
                {
                    await trabajo(ct);
                    return Resultado.Correcto();
                },
                c),
            null, cancelacion);
}
