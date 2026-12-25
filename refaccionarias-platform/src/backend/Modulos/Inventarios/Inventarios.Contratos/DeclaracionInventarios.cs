using Plataforma.Compartido.Modulos;

namespace Plataforma.Inventarios.Contratos;

/// <summary>Permisos que declara INV (SPEC-INV-001 §5.1 y SPEC-INV-002 §5.1). Todos con alcance de sucursal. Se registran en <c>core_permiso</c> al arrancar.</summary>
public static class PermisosDeInventarios
{
    public const string ExistenciaConsultar = "inv.existencia.consultar";

    /// <summary>La cantidad exacta que otras sucursales dicen tener (SPEC-INV-003 §5.3, B-01, DEC-243 punto 2). Sin él, la existencia en red solo dice «hay» o «no hay». Alcance de empresa.</summary>
    public const string ExistenciaConsultarRedCantidad = "inv.existencia.consultar_red_cantidad";
    public const string MovimientoRegistrar = "inv.movimiento.registrar";
    public const string ReservaLiberar = "inv.reserva.liberar";
    public const string NegativoAutorizar = "inv.negativo.autorizar";
    public const string ConteoEjecutar = "inv.conteo.ejecutar";
    public const string AjusteSolicitar = "inv.ajuste.solicitar";

    /// <summary>Autorizar ajustes, mermas y las diferencias de un conteo. Admite un límite por rol (BR-CORE-004, duda N1: el valor real lo fija el negocio).</summary>
    public const string AjusteAutorizar = "inv.ajuste.autorizar";

    public const string TraspasoSolicitar = "inv.traspaso.solicitar";
    public const string TraspasoAutorizar = "inv.traspaso.autorizar";
    public const string TraspasoRecibir = "inv.traspaso.recibir";

    /// <summary>Verificar a mano y recalcular un saldo desde su origen (enmienda H-40, opción P1).</summary>
    public const string SaldoRecalcular = "inv.saldo.recalcular";
}

/// <summary>Tipos de evento que publica INV en la misma transacción del cambio (regla dura 11). Los de conteo, ajuste y traspaso son propuesta (SPEC-INV-002 duda T9).</summary>
public static class EventosDeInventarios
{
    public const string MovimientoRegistrado = "inv.movimiento.registrado";
    public const string ReservaCreada = "inv.reserva.creada";
    public const string ReservaConsumida = "inv.reserva.consumida";
    public const string ReservaLiberada = "inv.reserva.liberada";
    public const string SaldoBajoMinimo = "inv.saldo.bajo_minimo";
    public const string SaldoRecalculado = "inv.saldo.recalculado";
    public const string ConteoCerrado = "inv.conteo.cerrado";
    public const string ConteoAutorizado = "inv.conteo.autorizado";
    public const string AjusteAutorizado = "inv.ajuste.autorizado";
    public const string TraspasoSolicitado = "inv.traspaso.solicitado";
    public const string TraspasoAutorizado = "inv.traspaso.autorizado";
    public const string TraspasoRechazado = "inv.traspaso.rechazado";
    public const string AjusteSolicitado = "inv.ajuste.solicitado";
    public const string AjusteRechazado = "inv.ajuste.rechazado";
    public const string ConteoCancelado = "inv.conteo.cancelado";
    public const string TraspasoEnviado = "inv.traspaso.enviado";
    public const string TraspasoRecibido = "inv.traspaso.recibido";
    public const string TraspasoCerrado = "inv.traspaso.cerrado";
    public const string ExistenciaPublicada = "inv.existencia.publicada";
    public const string SolicitudRedRegistrada = "inv.solicitud_red.registrada";
    public const string SolicitudRedCancelada = "inv.solicitud_red.cancelada";
    public const string SolicitudRedRechazada = "inv.solicitud_red.rechazada";
    public const string AlmacenRegistrado = "inv.almacen.registrado";
    public const string AlmacenActualizado = "inv.almacen.actualizado";
    public const string UbicacionRegistrada = "inv.ubicacion.registrada";
    public const string UbicacionActualizada = "inv.ubicacion.actualizada";
    public const string ProductoAlmacenActualizado = "inv.producto_almacen.actualizado";

    // IT-876 (DEC-318, Q-011): lotes complementarios de un evento de conteo o de ajuste cuyas líneas no caben en uno solo. Mismo cuerpo de identificador y versión del documento, más lote, lotes y lineasTotales.
    public const string ConteoCerradoLote = "inv.conteo.cerrado.lote";
    public const string ConteoAutorizadoLote = "inv.conteo.autorizado.lote";
    public const string ConteoCanceladoLote = "inv.conteo.cancelado.lote";
    public const string AjusteSolicitadoLote = "inv.ajuste.solicitado.lote";
    public const string AjusteAutorizadoLote = "inv.ajuste.autorizado.lote";
    public const string AjusteRechazadoLote = "inv.ajuste.rechazado.lote";
}

/// <summary>Declaración del módulo INV: depende de CAT (y por él de CORE) y declara sus permisos. El rol semilla «Administrador de empresa» los trae todos.</summary>
public static class DeclaracionInventarios
{
    public const string Codigo = "inv";

    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    // Roles semilla de origen (permisos.md §3). «=0»: el rol lo trae con límite 0 (la matriz da «L» sin cifra; lo que exceda pide autorización).
    private const string Gerente = "Gerente de sucursal";
    private const string Supervisor = "Supervisor";
    private const string Supervisor0 = "Supervisor=0";
    private const string Vendedor = "Vendedor";
    private const string Cajero = "Cajero";
    private const string Almacenista = "Almacenista";
    private const string Comprador = "Comprador";
    private const string Administrativo = "Administrativo";
    private const string Direccion = "Dirección (consulta)";
    private const string Asesor = "Asesor de servicio";
    private const string Jefe = "Jefe de taller";
    private const string Mecanico = "Mecánico";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["cat"],
        Permisos:
        [
            new(PermisosDeInventarios.ExistenciaConsultar, "Consultar existencias, kardex, reservas, almacenes, negativos, resurtido y productos sin movimiento", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Cajero, Almacenista, Comprador, Administrativo, Direccion, Asesor, Jefe, Mecanico]),
            new(PermisosDeInventarios.ExistenciaConsultarRedCantidad, "Ver la cantidad exacta que otras sucursales dicen tener (sin él, solo «hay» o «no hay»)", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Almacenista]),
            new(PermisosDeInventarios.MovimientoRegistrar, "Registrar movimientos manuales y existencias de apertura; fijar mínimos y máximos", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Almacenista]),
            new(PermisosDeInventarios.ReservaLiberar, "Liberar una reserva a mano", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Almacenista]),
            new(PermisosDeInventarios.NegativoAutorizar, "Autorizar una salida sin existencia disponible", RolesSemilla: [RolAdministradorDeEmpresa, Gerente]),
            new(PermisosDeInventarios.ConteoEjecutar, "Abrir, capturar, cerrar y cancelar conteos físicos", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Almacenista]),
            new(PermisosDeInventarios.AjusteSolicitar, "Solicitar ajustes y mermas", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Almacenista]),
            new(PermisosDeInventarios.AjusteAutorizar, "Autorizar ajustes, mermas y diferencias de conteo, hasta el límite del rol", AdmiteLimite: true, RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor0]),
            new(PermisosDeInventarios.TraspasoSolicitar, "Solicitar y enviar traspasos entre almacenes", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Almacenista]),
            new(PermisosDeInventarios.TraspasoAutorizar, "Autorizar o rechazar traspasos entre almacenes", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor]),
            new(PermisosDeInventarios.TraspasoRecibir, "Recibir y cerrar traspasos entre almacenes", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Almacenista]),
            new(PermisosDeInventarios.SaldoRecalcular, "Verificar saldos a mano y recalcularlos desde su origen", RolesSemilla: [RolAdministradorDeEmpresa]),
        ]);
}
