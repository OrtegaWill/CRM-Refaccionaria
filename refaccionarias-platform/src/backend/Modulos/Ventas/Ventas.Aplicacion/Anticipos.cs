using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Filtros de <c>GET /ven/anticipos</c>.</summary>
public sealed record FiltroDeAnticipos(Guid? ClienteId, bool ConSaldo, string? OrigenTipo, Guid? OrigenId, string? Folio);

/// <summary>Un movimiento del anticipo: aplicación a un documento, su reversa (con <see cref="CompensaAId"/>) o devolución al cliente.</summary>
public sealed record MovimientoDeAnticipo(Guid AplicacionId, string Tipo, Guid? DocumentoId, decimal Importe, Guid? CompensaAId, decimal Reembolsado, DateTimeOffset CreadoEn);

/// <summary>El anticipo con sus movimientos, para <c>GET /ven/anticipos/{id}</c> (la terminal lo usa para recuperar una respuesta perdida).</summary>
public sealed record AnticipoConMovimientos(
    Guid Id, string Folio, PersonaNombrada Cliente, OrigenDeDocumento? Origen, decimal Importe, decimal Aplicado, decimal Devuelto, decimal Saldo, EstadoDeAnticipo Estado, string Moneda, int Version,
    DateTimeOffset CreadoEn, IReadOnlyList<MovimientoDeAnticipo> Aplicaciones);

/// <summary>Cuerpo de <c>POST /ven/anticipos/{id}/aplicar</c>.</summary>
public sealed record AplicarAnticipoPeticion(Guid AplicacionId, Guid DocumentoId, decimal? Importe, int? Version);

/// <summary>Cuerpo de <c>POST /ven/anticipos/{id}/devolver</c> (solo a saldo a favor; con dinero es <c>POST /pos/reembolsos</c>).</summary>
public sealed record DevolverAnticipoPeticion(Guid DevolucionId, decimal? Importe, Guid? MotivoId, string? Observaciones, Guid? AutorizacionId, int? Version);

/// <summary>La fila del anticipo con lo aplicado y lo devuelto, derivados de sus movimientos.</summary>
internal sealed record AnticipoLeido(
    Guid Id, string Folio, string FolioSerie, long FolioNumero, Guid ClienteId, string ClienteNombre, string? OrigenTipo, Guid? OrigenId, decimal Importe, string Moneda, int Version,
    DateTimeOffset CreadoEn, decimal Aplicado, decimal Devuelto)
{
    public decimal Saldo => Importe - Aplicado - Devuelto;

    public OrigenDeDocumento? Origen => OrigenTipo is { } t && OrigenId is { } i ? new OrigenDeDocumento(t, i) : null;

    /// <summary>Con saldo, vigente; sin saldo, aplicado si algo se aplicó y devuelto si todo se devolvió.</summary>
    public EstadoDeAnticipo Estado => Saldo > 0 ? EstadoDeAnticipo.Vigente : Aplicado > 0 ? EstadoDeAnticipo.Aplicado : EstadoDeAnticipo.Devuelto;

    public Anticipo ComoContrato() =>
        new(Id, Folio, new PersonaNombrada(ClienteId, ClienteNombre), Origen, Importe, Aplicado, Devuelto, Saldo, Estado, Moneda, Version, CreadoEn);
}

/// <summary>Lectura de anticipos de la sucursal de la sesión. Con <c>bloquear</c> toma <c>FOR UPDATE</c> de la fila del anticipo (nivel 3 del orden de bloqueo, después del documento).</summary>
public sealed class LectorDeAnticipos(IContextoOperacion contexto, ComandosSql sql)
{
    internal const string Columnas =
        "a.id, a.folio, a.folio_serie, a.folio_numero, a.cliente_id, a.cliente_nombre, a.origen_tipo, a.origen_id, a.importe, a.moneda, a.version, a.creado_en, "
        + "COALESCE((SELECT SUM(CASE WHEN x.compensa_a_id IS NULL THEN x.importe ELSE -x.importe END) FROM ven_anticipo_aplicacion x WHERE x.anticipo_id = a.id AND x.tipo = 'aplicacion'), 0) AS aplicado, "
        + "COALESCE((SELECT SUM(x.importe) FROM ven_anticipo_aplicacion x WHERE x.anticipo_id = a.id AND x.tipo = 'devolucion'), 0) AS devuelto";

    internal static AnticipoLeido Leer(System.Data.Common.DbDataReader l) =>
        new(
            l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetInt64(3), l.GetGuid(4), l.GetString(5), l.IsDBNull(6) ? null : l.GetString(6), Utiles.GuidONulo(l, 7), l.GetDecimal(8), l.GetString(9),
            l.GetInt32(10), ComandosSql.Fecha(l, 11), l.GetDecimal(12), l.GetDecimal(13));

    internal async Task<AnticipoLeido?> CargarAsync(Guid anticipoId, bool bloquear, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        if (bloquear)
        {
            // Primero la fila (FOR UPDATE), luego lo derivado: con el anticipo bloqueado nadie más le agrega movimientos.
            var bloqueada = await sql.ContarAsync(
                "SELECT COUNT(*) FROM (SELECT id FROM ven_anticipo WHERE id = @a AND empresa_id = @e AND sucursal_id = @s FOR UPDATE) b", cancelacion,
                ("@a", anticipoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
            if (bloqueada == 0)
            {
                return null;
            }
        }

        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM ven_anticipo a WHERE a.id = @a AND a.empresa_id = @e AND a.sucursal_id = @s", Leer, cancelacion,
            ("@a", anticipoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return filas.Count == 0 ? null : filas[0];
    }
}

/// <summary>
/// Anticipos (SPEC-VEN-003 §5.1, «Anticipos»; BR-VEN-012; FR-VEN-013; DEC-051). Un anticipo no es una venta: no tiene folio de venta, no mueve inventario ni se factura aquí. <b>Nunca abre
/// transacción:</b> recibir y devolver con dinero los llama POS dentro de la suya; aplicar y devolver a saldo a favor, la ruta de VEN con <see cref="ReintentoDeOperacion"/>.
/// <para>Orden de bloqueo (el común de los flujos de dinero): turno (POS) -> documento (<c>FOR UPDATE</c>) -> anticipo (<c>FOR UPDATE</c>) -> FIN -> folio -> inserciones, bitácora y eventos.</para>
/// Idempotente por <c>anticipoId</c>, <c>aplicacionId</c> y <c>devolucionId</c> (llaves primarias): repetir responde 409 con el registro.
/// </summary>
public sealed class Anticipos(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, LectorDeAnticipos lector, LectorDeDocumento documentos, ITerceros terceros, IConfiguracionDeEmpresa empresa,
    IAutorizaciones autorizaciones, IMotivos motivos, IIntegracionOpcional<ISaldosFavor> saldosFavor, IFolios folios, IReloj reloj, RegistroDeVentas registro) : IAnticipos
{
    public const string TipoDeFolio = "ven.anticipo";
    public const string DocumentoDeAutorizacion = "ven.anticipo";
    public const string AccionDevolver = PermisosDeVentas.AnticipoAutorizar;
    public const string TipoDeMotivoDeDevolucion = "devolucionAnticipo";
    public const string OrigenDeDevolucionASaldoFavor = "ven.anticipo_devolucion";
    private const int OrigenTipoMaximo = 64;

    public async Task<Resultado<AnticipoRecibido>> RecibirAsync(RecibirAnticipoComando comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        ExigirTransaccion();
        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        var errores = new List<DetalleError>();
        if (comando.AnticipoId == Guid.Empty)
        {
            errores.Add(new DetalleError("documentoId", "Es obligatorio: es el anticipoId que genera la terminal."));
        }

        if (comando.ClienteId == Guid.Empty)
        {
            errores.Add(new DetalleError("anticipo.clienteId", "Es obligatorio."));
        }

        if (comando.Importe <= 0 || Utiles.PasaDe(comando.Importe, 2))
        {
            errores.Add(new DetalleError("pagos", "Lo pagado menos el cambio debe ser mayor que cero, con dos decimales como máximo."));
        }

        if (comando.Origen is { } o && (string.IsNullOrWhiteSpace(o.Tipo) || o.Tipo.Length > OrigenTipoMaximo || o.Id == Guid.Empty))
        {
            errores.Add(new DetalleError("anticipo.origenTipo", $"El origen lleva tipo (hasta {OrigenTipoMaximo} caracteres) e identificador, o ninguno de los dos."));
        }

        if (comando.Observaciones is { Length: > Correcciones.ObservacionesMaximo })
        {
            errores.Add(new DetalleError("anticipo.observaciones", $"Admite hasta {Correcciones.ObservacionesMaximo} caracteres."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<AnticipoRecibido>(ErroresVentas.DatosInvalidos(errores));
        }

        if (await lector.CargarAsync(comando.AnticipoId, bloquear: false, cancelacion) is { } previo)
        {
            return Resultado.Fallo<AnticipoRecibido>(ErroresVentas.AnticipoRepetido(comando.AnticipoId, previo.ComoContrato()));
        }

        if (await sql.ContarAsync("SELECT COUNT(*) FROM ven_anticipo WHERE id = @a", cancelacion, ("@a", comando.AnticipoId)) > 0)
        {
            // El identificador existe en otra sucursal o empresa: no se revela nada de él.
            return Resultado.Fallo<AnticipoRecibido>(ErroresVentas.AnticipoRepetido(comando.AnticipoId, null));
        }

        var cliente = await terceros.ObtenerAsync(sesion.EmpresaId, comando.ClienteId, cancelacion);
        if (cliente is not null && cliente.EsPublicoGeneral)
        {
            return Resultado.Fallo<AnticipoRecibido>(ErroresVentas.AnticipoSinCliente());
        }

        if (cliente is null || cliente.Estado != "activo" || !cliente.Roles.Contains("cliente"))
        {
            return Resultado.Fallo<AnticipoRecibido>(ErroresVentas.ClienteInvalido());
        }

        var folio = await folios.SiguienteAsync(sesion.SucursalId, TipoDeFolio, cancelacion);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<AnticipoRecibido>(folio.Error!);
        }

        var moneda = await empresa.MonedaAsync(sesion.EmpresaId, cancelacion) ?? string.Empty;
        var origen = Utiles.Origen(actor, reloj.Ahora);
        var creadoEn = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_anticipo (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, origen_tipo, origen_id, importe, moneda, turno_id, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @serie, @numero, @folio, @cli, @nombre, @ot, @oi, @imp, @mon, @turno, {Utiles.ValoresDeCreacion})",
                cancelacion,
                origen.Con(
                    ("@id", comando.AnticipoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@serie", folio.Valor.Prefijo), ("@numero", folio.Valor.Numero), ("@folio", folio.Valor.Texto),
                    ("@cli", cliente.Id), ("@nombre", cliente.Nombre), ("@ot", comando.Origen?.Tipo), ("@oi", comando.Origen?.Id), ("@imp", comando.Importe), ("@mon", moneda), ("@turno", comando.TurnoId)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otra petición con el mismo anticipoId ganó: su dueño repite y la comprobación inicial responde 409.
            throw new OperacionGanadaPorOtraException("Otra petición registró el mismo anticipo.", ex);
        }

        await registro.BitacoraAsync(
            "ven_anticipo", comando.AnticipoId, "recibir", null,
            new Dictionary<string, object?>
            {
                ["folio"] = folio.Valor.Texto,
                ["clienteId"] = cliente.Id,
                ["origenTipo"] = comando.Origen?.Tipo,
                ["origenId"] = comando.Origen?.Id,
                ["importe"] = comando.Importe,
                ["turnoId"] = comando.TurnoId,
                ["motivoId"] = comando.MotivoId,
                ["observaciones"] = Limpio(comando.Observaciones),
            },
            cancelacion);
        await registro.EventoAsync(
            actor, EventosDeVentas.AnticipoRecibido,
            new
            {
                anticipoId = comando.AnticipoId,
                folio = folio.Valor.Texto,
                folioSerie = folio.Valor.Prefijo,
                folioNumero = folio.Valor.Numero,
                clienteId = cliente.Id,
                clienteNombre = cliente.Nombre, // IT-551 (SPEC-SYN-002 §7.3; DEC-265): la copia que se guarda; el central la necesita. Opcional, sin subir la versión.
                turnoId = comando.TurnoId, // IT-551: el turno que se guarda en ven_anticipo; opcional.
                origen = comando.Origen is { } og ? new { tipo = og.Tipo, id = og.Id } : null,
                importe = comando.Importe,
                saldo = comando.Importe,
                moneda,
                version = 1,
                creadoEn,
            },
            cancelacion);
        return Resultado.Correcto(
            new AnticipoRecibido(comando.AnticipoId, folio.Valor.Texto, new PersonaNombrada(cliente.Id, cliente.Nombre), moneda, comando.Importe, comando.Importe));
    }

    public async Task<Resultado<AplicacionDeAnticipo>> AplicarAsync(Guid anticipoId, Guid aplicacionId, Guid documentoId, decimal importe, CancellationToken cancelacion) =>
        await AplicarAsync(anticipoId, new AplicarAnticipoPeticion(aplicacionId, documentoId, importe, null), cancelacion);

    /// <summary>La ruta: igual que el contrato y, además, compara la <c>version</c> del anticipo que vio la terminal.</summary>
    public async Task<Resultado<AplicacionDeAnticipo>> AplicarAsync(Guid anticipoId, AplicarAnticipoPeticion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        ExigirTransaccion();
        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        var errores = new List<DetalleError>();
        if (peticion.AplicacionId == Guid.Empty)
        {
            errores.Add(new DetalleError("aplicacionId", "Es obligatorio: lo genera la terminal."));
        }

        if (peticion.DocumentoId == Guid.Empty)
        {
            errores.Add(new DetalleError("documentoId", "Es obligatorio."));
        }

        if (peticion.Importe is not { } aplicar || aplicar <= 0 || Utiles.PasaDe(aplicar, 2))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero, con dos decimales como máximo."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.DatosInvalidos(errores));
        }

        var importe = peticion.Importe!.Value;

        // 1) El documento y 2) el anticipo, en ese orden.
        var documento = await documentos.CargarAsync(peticion.DocumentoId, bloquear: true, cancelacion);
        if (documento is null)
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.NoExiste("El documento"));
        }

        var anticipo = await lector.CargarAsync(anticipoId, bloquear: true, cancelacion);
        if (anticipo is null)
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.NoExiste("El anticipo"));
        }

        var previa = await MovimientoAsync(peticion.AplicacionId, cancelacion);
        if (previa is not null)
        {
            var mismo = previa.Value.AnticipoId == anticipoId && previa.Value.Movimiento.Tipo == "aplicacion" && previa.Value.Movimiento.CompensaAId is null;
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.AplicacionDeAnticipoRepetida(peticion.AplicacionId, mismo ? previa.Value.Movimiento : null));
        }

        if (await sql.ContarAsync("SELECT COUNT(*) FROM ven_anticipo_aplicacion WHERE id = @a", cancelacion, ("@a", peticion.AplicacionId)) > 0)
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.AplicacionDeAnticipoRepetida(peticion.AplicacionId, null));
        }

        if (peticion.Version is { } version && version != anticipo.Version)
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.VersionObsoleta("El anticipo"));
        }

        if (documento.Estado != "confirmado")
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.Cancelado());
        }

        if (documento.ClienteId != anticipo.ClienteId)
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.DatoInvalido("documentoId", "El documento es de otro cliente: un anticipo solo se aplica a documentos de su cliente."));
        }

        if (anticipo.Origen is { } origenDelAnticipo)
        {
            var origenDelDocumento = (await sql.ListarAsync(
                "SELECT origen_tipo, origen_id FROM ven_documento WHERE id = @d AND empresa_id = @e AND sucursal_id = @s",
                l => (Tipo: l.IsDBNull(0) ? null : l.GetString(0), Id: Utiles.GuidONulo(l, 1)), cancelacion, ("@d", documento.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))[0];
            if (origenDelDocumento.Tipo != origenDelAnticipo.Tipo || origenDelDocumento.Id != origenDelAnticipo.Id)
            {
                return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.AnticipoDeOtroOrigen());
            }
        }

        if (importe > anticipo.Saldo)
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.AnticipoSinSaldo(anticipo.Saldo));
        }

        if (documento.Saldo <= 0)
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.SinSaldo(documento.Saldo));
        }

        if (importe > documento.Saldo)
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.PagoExcedeSaldo(documento.Saldo));
        }

        // 3) Inserciones: el movimiento, el anticipo (solo su versión) y el documento.
        var origen = Utiles.Origen(actor, reloj.Ahora);
        var creadoEn = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_anticipo_aplicacion (id, empresa_id, sucursal_id, anticipo_id, tipo, documento_id, importe, " + Utiles.ColumnasDeCreacion
                + ") VALUES (@id, @e, @s, @a, 'aplicacion', @d, @imp, " + Utiles.ValoresDeCreacion + ")",
                cancelacion, origen.Con(("@id", peticion.AplicacionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", anticipo.Id), ("@d", documento.Id), ("@imp", importe)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<AplicacionDeAnticipo>(ErroresVentas.AplicacionDeAnticipoRepetida(peticion.AplicacionId, null));
        }

        await TocarAsync(anticipo.Id, origen, cancelacion);
        var saldo = documento.Saldo - importe;
        var anticipos = documento.Anticipos + importe;
        _ = await sql.EjecutarAsync(
            $"UPDATE ven_documento SET importe_anticipos = @ant, saldo_por_pagar = @saldo, {Utiles.AsignacionDeCambio} WHERE id = @d AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, origen.Con(("@ant", anticipos), ("@saldo", saldo), ("@d", documento.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
        var versionDelDocumento = documento.Version + 1;
        var saldoDelAnticipo = anticipo.Saldo - importe;
        await registro.BitacoraAsync(
            "ven_anticipo", anticipo.Id, "aplicar", new Dictionary<string, object?> { ["saldo"] = anticipo.Saldo, ["version"] = anticipo.Version },
            new Dictionary<string, object?> { ["aplicacionId"] = peticion.AplicacionId, ["documentoId"] = documento.Id, ["importe"] = importe, ["saldo"] = saldoDelAnticipo, ["version"] = anticipo.Version + 1 },
            cancelacion);
        await registro.BitacoraAsync(
            "ven_documento", documento.Id, "aplicar_anticipo", new Dictionary<string, object?> { ["importeAnticipos"] = documento.Anticipos, ["saldoPorPagar"] = documento.Saldo },
            new Dictionary<string, object?> { ["aplicacionId"] = peticion.AplicacionId, ["anticipoId"] = anticipo.Id, ["importe"] = importe, ["importeAnticipos"] = anticipos, ["saldoPorPagar"] = saldo, ["version"] = versionDelDocumento },
            cancelacion);
        await EventoDeMovimientoAsync(
            actor, EventosDeVentas.AnticipoAplicado, anticipo, saldoDelAnticipo, anticipo.Version + 1, new MovimientoDeAnticipo(peticion.AplicacionId, "aplicacion", documento.Id, importe, null, 0m, creadoEn), cancelacion);
        await EventoDeSaldoDelDocumentoAsync(actor, documento, new { tipo = "anticipo", id = peticion.AplicacionId, importe }, anticipos, saldo, versionDelDocumento, cancelacion);
        return Resultado.Correcto(new AplicacionDeAnticipo(anticipo.Id, documento.Id, importe, saldoDelAnticipo, saldo, saldo == 0, versionDelDocumento));
    }

    public async Task<Resultado<AnticipoDevuelto>> DevolverAsync(DevolverAnticipoComando comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        ExigirTransaccion();
        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        var errores = new List<DetalleError>();
        if (comando.DevolucionId == Guid.Empty)
        {
            errores.Add(new DetalleError("devolucionId", "Es obligatorio: lo genera la terminal."));
        }

        if (comando.Importe <= 0 || Utiles.PasaDe(comando.Importe, 2))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero, con dos decimales como máximo."));
        }

        if (comando.Observaciones is { Length: > Correcciones.ObservacionesMaximo })
        {
            errores.Add(new DetalleError("observaciones", $"Admite hasta {Correcciones.ObservacionesMaximo} caracteres."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<AnticipoDevuelto>(ErroresVentas.DatosInvalidos(errores));
        }

        // Con dinero (POS) lo reembolsado es todo lo devuelto; sin dinero (ruta de VEN), cero y va a saldo a favor.
        if (comando.ImporteReembolsado != 0m && comando.ImporteReembolsado != comando.Importe)
        {
            return Resultado.Fallo<AnticipoDevuelto>(ErroresVentas.DatoInvalido("reembolsos", "Lo reembolsado debe ser todo lo que se devuelve del anticipo."));
        }

        var anticipo = await lector.CargarAsync(comando.AnticipoId, bloquear: true, cancelacion);
        if (anticipo is null)
        {
            return Resultado.Fallo<AnticipoDevuelto>(ErroresVentas.NoExiste("El anticipo"));
        }

        var previa = await MovimientoAsync(comando.DevolucionId, cancelacion);
        if (previa is not null || await sql.ContarAsync("SELECT COUNT(*) FROM ven_anticipo_aplicacion WHERE id = @a", cancelacion, ("@a", comando.DevolucionId)) > 0)
        {
            var mismo = previa is { } p && p.AnticipoId == anticipo.Id && p.Movimiento.Tipo == "devolucion";
            return Resultado.Fallo<AnticipoDevuelto>(ErroresVentas.DevolucionRepetida(comando.DevolucionId, mismo ? previa!.Value.Movimiento : null));
        }

        if (comando.Version != anticipo.Version)
        {
            return Resultado.Fallo<AnticipoDevuelto>(ErroresVentas.VersionObsoleta("El anticipo"));
        }

        if (comando.MotivoId == Guid.Empty || !await motivos.ExisteActivoDeTipoAsync(actor.EmpresaId, comando.MotivoId, TipoDeMotivoDeDevolucion, cancelacion))
        {
            return Resultado.Fallo<AnticipoDevuelto>(ErroresVentas.DatoInvalido("motivoId", "Es obligatorio: un motivo activo de devolución de anticipo."));
        }

        if (comando.Importe > anticipo.Saldo)
        {
            return Resultado.Fallo<AnticipoDevuelto>(ErroresVentas.AnticipoSinSaldo(anticipo.Saldo));
        }

        var aSaldoFavor = comando.ImporteReembolsado == 0m;
        ISaldosFavor? favor = null;
        if (aSaldoFavor && (favor = await saldosFavor.ObtenerAsync(cancelacion)) is null)
        {
            return Resultado.Fallo<AnticipoDevuelto>(ErroresVentas.SaldoFavorNoDisponible());
        }

        // La autorización de otra persona (§9), de un solo uso y ligada a este anticipo, al importe y a cómo se devuelve (DEC-125). Límite del solicitante: cero.
        var huella = Utiles.IdentificadorDe($"ven.anticipo.devolver|{anticipo.Id:N}|{Utiles.Texto(comando.Importe)}|{(aSaldoFavor ? "saldoFavor" : "reembolso")}");
        var peticion = new PeticionDeAutorizacion(
            AccionDevolver, DocumentoDeAutorizacion, huella, comando.Importe, UnidadDeValor.Importe, 0m, MotivoRequerido: true,
            Descripcion: aSaldoFavor ? "Devolver un anticipo como saldo a favor" : "Devolver un anticipo en dinero",
            Detalles: [new DetalleDeAutorizacion("Anticipo", anticipo.Folio), new DetalleDeAutorizacion("Cliente", anticipo.ClienteNombre), new DetalleDeAutorizacion("Importe", Utiles.Texto(comando.Importe))]);
        var autorizada = await Correcciones.ExigirAsync(
            autorizaciones, peticion, comando.AutorizacionId is { } id ? [id] : [], new HashSet<Guid>(), esElPrimero: true, cancelacion);
        if (!autorizada.EsCorrecto)
        {
            return Resultado.Fallo<AnticipoDevuelto>(autorizada.Error!);
        }

        // FIN: lo devuelto sin dinero queda como saldo a favor del cliente.
        Guid? saldoFavorId = null;
        if (favor is not null)
        {
            var registrado = await favor.RegistrarAsync(
                anticipo.ClienteId, new OrigenDeOperacion(OrigenDeDevolucionASaldoFavor, comando.DevolucionId), comando.Importe, "Devolución del anticipo " + anticipo.Folio, cancelacion);
            if (!registrado.EsCorrecto)
            {
                return Resultado.Fallo<AnticipoDevuelto>(registrado.Error!);
            }

            saldoFavorId = registrado.Valor.SaldoFavorId;
        }

        var origen = Utiles.Origen(actor, reloj.Ahora);
        var creadoEn = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_anticipo_aplicacion (id, empresa_id, sucursal_id, anticipo_id, tipo, importe, importe_reembolsado, saldo_favor_id, motivo_id, autorizacion_id, turno_id, "
                + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @a, 'devolucion', @imp, @rem, @sf, @m, @aut, @turno, " + Utiles.ValoresDeCreacion + ")",
                cancelacion,
                origen.Con(
                    ("@id", comando.DevolucionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", anticipo.Id), ("@imp", comando.Importe), ("@rem", comando.ImporteReembolsado),
                    ("@sf", saldoFavorId), ("@m", comando.MotivoId), ("@aut", autorizada.Valor), ("@turno", comando.TurnoId)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<AnticipoDevuelto>(ErroresVentas.DevolucionRepetida(comando.DevolucionId, null));
        }

        await TocarAsync(anticipo.Id, origen, cancelacion);
        var saldo = anticipo.Saldo - comando.Importe;
        var version = anticipo.Version + 1;
        var estado = anticipo with { Devuelto = anticipo.Devuelto + comando.Importe, Version = version };
        await registro.BitacoraAsync(
            "ven_anticipo", anticipo.Id, "devolver", new Dictionary<string, object?> { ["saldo"] = anticipo.Saldo, ["version"] = anticipo.Version },
            new Dictionary<string, object?>
            {
                ["devolucionId"] = comando.DevolucionId,
                ["importe"] = comando.Importe,
                ["reembolsado"] = comando.ImporteReembolsado,
                ["saldoFavorGenerado"] = aSaldoFavor ? comando.Importe : 0m,
                ["motivoId"] = comando.MotivoId,
                ["observaciones"] = Limpio(comando.Observaciones),
                ["turnoId"] = comando.TurnoId,
                ["saldo"] = saldo,
                ["version"] = version,
            },
            cancelacion, autorizada.Valor);
        await EventoDeAnticipo.PublicarAsync(
            registro, actor, EventosDeVentas.AnticipoDevuelto, anticipo, saldo, version,
            new MovimientoDeAnticipo(comando.DevolucionId, "devolucion", null, comando.Importe, null, comando.ImporteReembolsado, creadoEn), cancelacion,
            new EventoDeAnticipo.DatosDeLaDevolucion(saldoFavorId, comando.MotivoId, autorizada.Valor, comando.TurnoId));
        return Resultado.Correcto(
            new AnticipoDevuelto(anticipo.Id, comando.DevolucionId, anticipo.Folio, comando.Importe, comando.ImporteReembolsado, aSaldoFavor ? comando.Importe : 0m, saldo, estado.Estado, version));
    }

    public async Task<IReadOnlyList<Anticipo>> ConsultarAsync(Guid clienteId, OrigenDeDocumento? origen, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var condicion = "a.empresa_id = @e AND a.sucursal_id = @s AND a.cliente_id = @c";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", clienteId) };
        if (origen is not null)
        {
            condicion += " AND a.origen_tipo = @ot AND a.origen_id = @oi";
            p.Add(("@ot", origen.Tipo));
            p.Add(("@oi", origen.Id));
        }

        var filas = await sql.ListarAsync(
            $"SELECT {LectorDeAnticipos.Columnas} FROM ven_anticipo a WHERE {condicion} ORDER BY a.creado_en, a.id", LectorDeAnticipos.Leer, cancelacion, [.. p]);
        return [.. filas.Select(f => f.ComoContrato())];
    }

    /// <summary><c>GET /ven/anticipos/{id}</c>: el anticipo y sus movimientos, del más antiguo al más reciente.</summary>
    public async Task<AnticipoConMovimientos?> ObtenerAsync(Guid anticipoId, CancellationToken cancelacion)
    {
        var a = await lector.CargarAsync(anticipoId, bloquear: false, cancelacion);
        if (a is null)
        {
            return null;
        }

        var sesion = contexto.SesionRequerida;
        var movimientos = await sql.ListarAsync(
            "SELECT id, tipo, documento_id, importe, compensa_a_id, importe_reembolsado, creado_en FROM ven_anticipo_aplicacion WHERE anticipo_id = @a AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id",
            l => new MovimientoDeAnticipo(l.GetGuid(0), l.GetString(1), Utiles.GuidONulo(l, 2), l.GetDecimal(3), Utiles.GuidONulo(l, 4), l.GetDecimal(5), ComandosSql.Fecha(l, 6)), cancelacion,
            ("@a", anticipoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return new AnticipoConMovimientos(
            a.Id, a.Folio, new PersonaNombrada(a.ClienteId, a.ClienteNombre), a.Origen, a.Importe, a.Aplicado, a.Devuelto, a.Saldo, a.Estado, a.Moneda, a.Version, a.CreadoEn, movimientos);
    }

    /// <summary><c>GET /ven/anticipos?clienteId&amp;conSaldo&amp;origenTipo&amp;origenId&amp;folio</c>, del más reciente al más antiguo (orden total por id).</summary>
    public async Task<PaginaDeDatos<Anticipo>> ListarAsync(FiltroDeAnticipos filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var sesion = contexto.SesionRequerida;
        var condicion = "a.empresa_id = @e AND a.sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (filtro.ClienteId is { } cliente)
        {
            condicion += " AND a.cliente_id = @c";
            p.Add(("@c", cliente));
        }

        if (filtro.OrigenTipo is { } ot)
        {
            condicion += " AND a.origen_tipo = @ot";
            p.Add(("@ot", ot));
        }

        if (filtro.OrigenId is { } oi)
        {
            condicion += " AND a.origen_id = @oi";
            p.Add(("@oi", oi));
        }

        if (filtro.Folio is { } folio)
        {
            condicion += " AND a.folio = @folio";
            p.Add(("@folio", folio));
        }

        var conSaldo = filtro.ConSaldo ? " WHERE t.importe - t.aplicado - t.devuelto > 0" : string.Empty;
        var desde = $"FROM (SELECT {LectorDeAnticipos.Columnas} FROM ven_anticipo a WHERE {condicion}) t{conSaldo}";
        var total = await sql.ContarAsync($"SELECT COUNT(*) {desde}", cancelacion, [.. p]);
        var filas = await sql.ListarAsync(
            $"SELECT t.* {desde} ORDER BY t.creado_en DESC, t.id DESC LIMIT @lim OFFSET @off", LectorDeAnticipos.Leer, cancelacion,
            [.. p, ("@lim", pagina.Tamano), ("@off", (pagina.Pagina - 1) * pagina.Tamano)]);
        return new PaginaDeDatos<Anticipo>([.. filas.Select(f => f.ComoContrato())], pagina.Pagina, pagina.Tamano, (int)total);
    }

    private void ExigirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Los anticipos se registran dentro de la transacción de quien los llama (SPEC-VEN-003 §5.1).");
        }
    }

    private async Task<(Guid AnticipoId, MovimientoDeAnticipo Movimiento)?> MovimientoAsync(Guid id, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            "SELECT anticipo_id, id, tipo, documento_id, importe, compensa_a_id, importe_reembolsado, creado_en FROM ven_anticipo_aplicacion WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            l => (l.GetGuid(0), new MovimientoDeAnticipo(l.GetGuid(1), l.GetString(2), Utiles.GuidONulo(l, 3), l.GetDecimal(4), Utiles.GuidONulo(l, 5), l.GetDecimal(6), ComandosSql.Fecha(l, 7))), cancelacion,
            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return filas.Count == 0 ? null : filas[0];
    }

    private Task<int> TocarAsync(Guid anticipoId, (string, object?)[] origen, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return sql.EjecutarAsync(
            $"UPDATE ven_anticipo SET {Utiles.AsignacionDeCambio} WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", cancelacion,
            origen.Con(("@a", anticipoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
    }

    internal Task EventoDeMovimientoAsync(
        Actor actor, string tipo, AnticipoLeido anticipo, decimal saldo, int version, MovimientoDeAnticipo m, CancellationToken cancelacion) =>
        EventoDeAnticipo.PublicarAsync(registro, actor, tipo, anticipo, saldo, version, m, cancelacion);

    private async Task EventoDeSaldoDelDocumentoAsync(Actor actor, DocumentoAbierto d, object causa, decimal anticipos, decimal saldo, int version, CancellationToken cancelacion)
    {
        if (saldo == 0)
        {
            await registro.EventoAsync(
                actor, EventosDeVentas.DocumentoPagado,
                new
                {
                    documentoId = d.Id,
                    folio = d.Folio,
                    clienteId = d.ClienteId,
                    total = d.Total,
                    cubiertoConCredito = d.ImporteACredito > 0,
                    estado = d.Estado,
                    causa,
                    importeACredito = d.ImporteACredito,
                    importePagado = d.Pagado,
                    importeAnticipos = anticipos,
                    importeSaldoFavor = d.SaldoFavor,
                    importeDevuelto = d.Devuelto,
                    saldoPorPagar = saldo,
                    version,
                },
                cancelacion);
            return;
        }

        await registro.EventoAsync(
            actor, EventosDeVentas.DocumentoSaldoActualizado,
            new
            {
                documentoId = d.Id,
                folio = d.Folio,
                estado = d.Estado,
                causa,
                importeACredito = d.ImporteACredito,
                importePagado = d.Pagado,
                importeAnticipos = anticipos,
                importeSaldoFavor = d.SaldoFavor,
                importeDevuelto = d.Devuelto,
                saldoPorPagar = saldo,
                version,
            },
            cancelacion);
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}

/// <summary>El cuerpo común de <c>ven.anticipo.aplicado</c>, <c>.regresado</c> y <c>.devuelto</c> (SPEC-VEN-003 §5.1, «Eventos publicados»).</summary>
internal static class EventoDeAnticipo
{
    /// <summary>Lo que la fila de una devolución guarda además del movimiento (IT-551, SPEC-SYN-002 §7.3; DEC-265): viaja dentro de <c>aplicacion</c> de <c>ven.anticipo.devuelto</c>.</summary>
    public sealed record DatosDeLaDevolucion(Guid? SaldoFavorId, Guid MotivoId, Guid? AutorizacionId, Guid? TurnoId);

    public static Task PublicarAsync(
        RegistroDeVentas registro, Actor actor, string tipo, AnticipoLeido anticipo, decimal saldo, int version, MovimientoDeAnticipo m, CancellationToken cancelacion,
        DatosDeLaDevolucion? devolucion = null) =>
        registro.EventoAsync(
            actor, tipo,
            new
            {
                anticipoId = anticipo.Id,
                folio = anticipo.Folio,
                clienteId = anticipo.ClienteId,
                origen = anticipo.Origen is { } o ? new { tipo = o.Tipo, id = o.Id } : null,
                importe = anticipo.Importe,
                saldo,
                version,
                aplicacion = devolucion is { } d
                    ? (object)new
                    {
                        aplicacionId = m.AplicacionId,
                        tipo = m.Tipo,
                        documentoId = m.DocumentoId,
                        importe = m.Importe,
                        compensaAId = m.CompensaAId,
                        creadoEn = m.CreadoEn,
                        importeReembolsado = m.Reembolsado,
                        saldoFavorId = d.SaldoFavorId,
                        motivoId = d.MotivoId,
                        autorizacionId = d.AutorizacionId,
                        turnoId = d.TurnoId,
                    }
                    : new { aplicacionId = m.AplicacionId, tipo = m.Tipo, documentoId = m.DocumentoId, importe = m.Importe, compensaAId = m.CompensaAId, creadoEn = m.CreadoEn },
            },
            cancelacion);
}

/// <summary>
/// Regresa al saldo de sus anticipos lo aplicado a un documento que se cancela (todo) o se devuelve (la parte <c>aAnticipos</c> del reparto). Nunca se convierte en dinero. Cada reversa es una fila
/// nueva con <c>compensa_a_id</c>; se regresa de la aplicación más reciente a la más antigua. Bloquea los anticipos por identificador (nivel 3, después del documento, que ya bloqueó quien llama).
/// Publica <c>ven.anticipo.regresado</c> por reversa, antes del evento del documento.
/// </summary>
public sealed class RegresoDeAnticipos(IContextoOperacion contexto, ComandosSql sql, LectorDeAnticipos lector, IGeneradorIdentificador identificadores, IReloj reloj, RegistroDeVentas registro)
{
    private sealed record Viva(Guid Id, Guid AnticipoId, decimal Restante);

    /// <summary>Lo aplicado que sigue vivo en el documento (sin lo ya regresado).</summary>
    public async Task<decimal> VivoAsync(Guid documentoId, CancellationToken cancelacion) => (await VivasAsync(documentoId, cancelacion)).Sum(v => v.Restante);

    /// <summary>Regresa hasta <paramref name="importe"/> (o todo, con <c>null</c>) y devuelve lo regresado.</summary>
    public async Task<decimal> RegresarAsync(Guid documentoId, decimal? importe, string origenTipo, Guid origenId, CancellationToken cancelacion)
    {
        var vivas = await VivasAsync(documentoId, cancelacion);
        var porRegresar = importe ?? vivas.Sum(v => v.Restante);
        if (porRegresar <= 0)
        {
            return 0m;
        }

        // Los anticipos, por identificador: el mismo orden en toda operación.
        var leidos = new Dictionary<Guid, AnticipoLeido>();
        foreach (var id in vivas.Select(v => v.AnticipoId).Distinct().Order())
        {
            leidos[id] = await lector.CargarAsync(id, bloquear: true, cancelacion) ?? throw new InvalidOperationException("Un anticipo aplicado al documento no se encuentra.");
        }

        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        var origen = Utiles.Origen(actor, reloj.Ahora);
        var creadoEn = Utiles.Truncar(reloj.Ahora);
        var regresado = 0m;
        foreach (var v in vivas)
        {
            var tomar = Math.Min(v.Restante, porRegresar - regresado);
            if (tomar <= 0)
            {
                break;
            }

            var id = identificadores.Nuevo();
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_anticipo_aplicacion (id, empresa_id, sucursal_id, anticipo_id, tipo, documento_id, importe, compensa_a_id, origen_tipo, origen_id, " + Utiles.ColumnasDeCreacion
                + ") VALUES (@id, @e, @s, @a, 'aplicacion', @d, @imp, @c, @ot, @oi, " + Utiles.ValoresDeCreacion + ")",
                cancelacion,
                origen.Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", v.AnticipoId), ("@d", documentoId), ("@imp", tomar), ("@c", v.Id), ("@ot", origenTipo), ("@oi", origenId)));
            _ = await sql.EjecutarAsync(
                $"UPDATE ven_anticipo SET {Utiles.AsignacionDeCambio} WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", cancelacion,
                origen.Con(("@a", v.AnticipoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
            var anterior = leidos[v.AnticipoId];
            var ahora = anterior with { Aplicado = anterior.Aplicado - tomar, Version = anterior.Version + 1 };
            leidos[v.AnticipoId] = ahora;
            await registro.BitacoraAsync(
                "ven_anticipo", v.AnticipoId, "regresar", new Dictionary<string, object?> { ["saldo"] = anterior.Saldo, ["version"] = anterior.Version },
                new Dictionary<string, object?> { ["aplicacionId"] = id, ["compensaAId"] = v.Id, ["documentoId"] = documentoId, ["importe"] = tomar, ["origenTipo"] = origenTipo, ["origenId"] = origenId, ["saldo"] = ahora.Saldo, ["version"] = ahora.Version },
                cancelacion);
            await EventoDeAnticipo.PublicarAsync(
                registro, actor, EventosDeVentas.AnticipoRegresado, ahora, ahora.Saldo, ahora.Version, new MovimientoDeAnticipo(id, "aplicacion", documentoId, tomar, v.Id, 0m, creadoEn), cancelacion);
            regresado += tomar;
        }

        // El reparto nunca pide más de lo vivo; si pasara, es un error de programa y no un ajuste (SPEC-VEN-003 §5.1).
        return regresado != porRegresar ? throw new InvalidOperationException("Lo que se regresa a los anticipos no cuadra con lo aplicado al documento.") : regresado;
    }

    private async Task<List<Viva>> VivasAsync(Guid documentoId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return [.. (await sql.ListarAsync(
            "SELECT a.id, a.anticipo_id, a.importe - COALESCE((SELECT SUM(r.importe) FROM ven_anticipo_aplicacion r WHERE r.compensa_a_id = a.id), 0) FROM ven_anticipo_aplicacion a "
            + "WHERE a.documento_id = @d AND a.tipo = 'aplicacion' AND a.compensa_a_id IS NULL AND a.empresa_id = @e AND a.sucursal_id = @s ORDER BY a.creado_en DESC, a.id DESC",
            l => new Viva(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2)), cancelacion, ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))
            .Where(v => v.Restante > 0)];
    }
}
