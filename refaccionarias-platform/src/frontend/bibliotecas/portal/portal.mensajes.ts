/**
 * Códigos de error del portal (`ErroresDelPortal` en `Core.Dominio/Portal/AccesoDelPortal.cs`, copiados a propósito, L4)
 * y su texto. La política de contraseña la valida el servidor: aquí no se copia el mínimo (D4).
 */
export const CODIGO_SESION_REQUERIDA = 'portal.sesion.requerida';
export const CODIGO_ACCESO_NO_VALIDO = 'portal.acceso.no_valido';
export const CODIGO_SEGUNDO_FACTOR_REQUERIDO = 'portal.segundo_factor.requerido';
export const CODIGO_SESION_CONFIRMAR = 'portal.sesion.confirmar';
export const CODIGO_ACCESO_ESPERA = 'portal.acceso.espera';
export const CODIGO_MARCA_NO_VALIDA = 'portal.marca.no_valida';
export const CODIGO_INVITACION_NO_VALIDA = 'portal.invitacion.no_valida';
export const CODIGO_CONTRASENA_NO_CUMPLE = 'portal.contrasena.no_cumple_politica';
export const CODIGO_CODIGO_NO_VALIDO = 'portal.segundo_factor.codigo_no_valido';
export const CODIGO_SIN_CONFIGURACION = 'portal.configuracion.incompleta';

export const MENSAJES_PORTAL: Readonly<Record<string, string>> = {
  [CODIGO_SESION_REQUERIDA]: 'Tu sesión del portal terminó. Vuelve a entrar.',
  [CODIGO_ACCESO_NO_VALIDO]: 'Correo o contraseña no válidos.',
  [CODIGO_SEGUNDO_FACTOR_REQUERIDO]: 'Falta confirmar tu segundo factor.',
  [CODIGO_SESION_CONFIRMAR]: 'Esta acción pide repetir tu segundo factor.',
  [CODIGO_ACCESO_ESPERA]: 'Demasiados intentos. Espera antes de volver a intentar.',
  [CODIGO_MARCA_NO_VALIDA]: 'La sesión de esta pestaña ya no es válida. Vuelve a entrar.',
  [CODIGO_INVITACION_NO_VALIDA]: 'La invitación no existe, ya se usó o venció. Pide una nueva.',
  [CODIGO_CONTRASENA_NO_CUMPLE]: 'La contraseña o los datos no cumplen la política del portal.',
  [CODIGO_CODIGO_NO_VALIDO]: 'El código no es válido o ya se usó.',
  [CODIGO_SIN_CONFIGURACION]: 'El portal no está configurado. Avisa al administrador.',
};

/** Reglas de `ContrasenaDelPortal` (campo `mensaje` del detalle). Sin cifras: el mínimo es parámetro del servidor. */
export const MENSAJES_REGLA_CONTRASENA: Readonly<Record<string, string>> = {
  largo: 'La contraseña no tiene el largo que pide el portal.',
  comun: 'Esa contraseña es muy común o apareció en filtraciones. Elige otra.',
  'contiene-correo': 'La contraseña no puede contener tu correo.',
};

/**
 * Empresas, sucursales, enlace e invitación (IT-644): `ErroresCore`, `ErroresSincronizacion` y `RespuestasApi`, copiados a
 * propósito (L4). Un código que no esté aquí muestra el texto del servidor.
 */
export const CODIGO_PERMISO_DENEGADO = 'core.permiso.denegado';
export const CODIGO_NO_EXISTE = 'core.no_existe';
export const CODIGO_VERSION_OBSOLETA = 'core.version_obsoleta';
export const CODIGO_DATOS_INVALIDOS = 'core.datos_invalidos';

export const MENSAJES_ORGANIZACION: Readonly<Record<string, string>> = {
  [CODIGO_PERMISO_DENEGADO]: 'No tienes permiso para esta acción. Pídelo al administrador.',
  [CODIGO_NO_EXISTE]: 'Ya no existe o no está a tu alcance. Actualiza la lista.',
  [CODIGO_VERSION_OBSOLETA]:
    'Otra persona cambió esto mientras lo editabas. Se cargó la versión nueva; tus datos siguen escritos: revísalos y guarda otra vez.',
  'core.empresa.identificador_fiscal_repetido': 'Ya hay una empresa con ese identificador fiscal.',
  'core.sucursal.codigo_repetido': 'Ya hay una sucursal con ese código en la empresa.',
  'syn.enlace.modo_no_valido': 'El modo del código de enlace no es válido.',
  'syn.enlace.transicion_invalida': 'El enlace no está en un estado que permita esa acción.',
};

export const MENSAJE_SIN_PERMISO_LISTA =
  'No tienes permiso para ver esta lista. Pídelo al administrador.';
export const MENSAJE_REVOCAR_CANCELADO = 'No se revocó el enlace: no se repitió el segundo factor.';
export const MENSAJE_INVITAR_CANCELADO =
  'No se envió la invitación: no se repitió el segundo factor.';

/**
 * Cola de revisión (IT-665): motivos y estados de `ReglasDeAplicacion`, copiados a propósito (L4). Los rechazos `syn.revision.*`
 * no se traducen: se muestra el texto del servidor, que dice la regla.
 */
export const MOTIVOS_DE_REVISION: Readonly<Record<string, string>> = {
  falta: 'Falta un dato anterior',
  detras: 'Detrás de otra operación detenida',
  esperaVencida: 'Venció la espera',
  otraEmpresa: 'Es de otra empresa',
  error: 'Error al aplicar',
  version: 'Versión incompatible',
  sinAplicador: 'El central no sabe aplicarla',
};

export const ESTADOS_DE_REVISION: Readonly<Record<string, string>> = {
  enEspera: 'En espera',
  enRevision: 'En revisión',
  cerrada: 'Cerrada',
};

export const MENSAJE_NOTA_OBLIGATORIA = 'Escribe una nota que explique la decisión.';
export const MENSAJE_NOTA_LARGA = 'La nota admite 500 caracteres como máximo.';
export const MENSAJE_SIN_CONFIRMAR =
  'No se confirmó si se hizo. Revisa la lista antes de repetir la acción.';

/**
 * PCs y órdenes (IT-678): códigos de `ErroresSincronizacion`, tipos de `TiposDeOrden`, estados de `EstadosDeOrden` y de
 * `Dispositivo.NombreDeEstado`, copiados a propósito (L4). Un valor que no esté aquí se muestra tal cual.
 */
export const CODIGO_ORDEN_NO_CANCELABLE = 'syn.orden.transicion_invalida';
export const CODIGO_ESTADO_DE_ORDEN_NO_VALIDO = 'syn.orden.estado_no_valido';

export const MENSAJES_ORDENES: Readonly<Record<string, string>> = {
  [CODIGO_ORDEN_NO_CANCELABLE]:
    'Esa orden ya no se puede cancelar: solo una pendiente, vigente y que la sucursal aún no recibió. La de suspender la venta no se cancela.',
  [CODIGO_ESTADO_DE_ORDEN_NO_VALIDO]: 'El estado elegido para filtrar no es válido.',
};

export const TIPOS_DE_ORDEN: Readonly<Record<string, string>> = {
  suspenderPc: 'Suspender PC',
  revocarPc: 'Revocar PC',
  suspenderVenta: 'Suspender la venta',
  reanudarVenta: 'Reanudar la venta',
  altaPc: 'Dar de alta una PC',
  renombrarPc: 'Renombrar PC',
  reactivarPc: 'Reactivar PC',
  reasignarPc: 'Asignar caja a una PC',
};

export const ESTADOS_DE_ORDEN: Readonly<Record<string, string>> = {
  pendiente: 'Pendiente',
  ejecutada: 'Ejecutada',
  rechazada: 'Rechazada',
  vencida: 'Vencida',
  cancelada: 'Cancelada',
};

export const ESTADOS_DE_PC: Readonly<Record<string, string>> = {
  pendiente: 'Pendiente de activar',
  activa: 'Activa',
  suspendida: 'Suspendida',
  revocada: 'Revocada',
};

export const MENSAJE_REVOCAR_PC_CANCELADO = 'No se revocó la PC: no se repitió el segundo factor.';
export const MENSAJE_ORDEN_PENDIENTE = 'Queda pendiente de que la sucursal se conecte.';

/**
 * Administración de PCs, F1 (IT-696): códigos de `ErroresSincronizacion` y de POS que el servidor puede dar al renombrar,
 * reactivar y asignar caja (también como `detalle` de la orden rechazada por la sucursal), copiados a propósito (L4).
 */
export const CODIGO_NOMBRE_REPETIDO = 'syn.dispositivo.nombre_repetido';

export const MENSAJES_ADMINISTRACION_DE_PCS: Readonly<Record<string, string>> = {
  'syn.dispositivo.transicion_invalida':
    'La PC no está en un estado que permita esa acción. Actualiza la lista.',
  [CODIGO_NOMBRE_REPETIDO]: 'Ya hay otra PC con ese nombre en la sucursal.',
  'pos.caja.con_turno_abierto': 'La caja tiene un turno abierto: ciérralo antes de cambiarla.',
  'pos.caja.dispositivo_ya_asignado': 'Esa caja ya tiene otra PC asignada.',
  'pos.caja.inactiva': 'La caja está inactiva.',
  'core.licencia.tope_alcanzado': 'La licencia ya no permite activar más PCs.',
  fuera_de_lista: 'La sucursal no reconoció esa PC en su lista.',
};

export const MENSAJE_NOMBRE_DE_PC = 'Escribe un nombre de 1 a 100 caracteres.';
export const MENSAJE_REACTIVAR_CANCELADO = 'No se reactivó la PC: no se repitió el segundo factor.';
export const MENSAJE_CAJA_CON_TURNO =
  'No se puede cambiar la caja: tiene un turno abierto. Ciérralo primero.';
export const MENSAJE_CAJAS_NO_DISPONIBLES =
  'No se pudieron leer las cajas de la sucursal. Actualiza la lista.';

/**
 * Emergencia del portal (IT-679c; propuesta de enmienda a SPEC-SYN-005 §5 bis y §3): códigos de `ErroresSincronizacion`
 * y de `PedirCierreDeEmergencia`, y estados de la emergencia y de su orden, copiados a propósito (L4).
 */
export const CODIGO_EMERGENCIA_ACTIVA = 'syn.emergencia.activa';
export const CODIGO_EMERGENCIA_EN_LINEA = 'syn.emergencia.sucursal_en_linea';
export const CODIGO_EMERGENCIA_NO_CONFIGURADA = 'syn.emergencia.no_configurada';
export const CODIGO_EMERGENCIA_TRANSICION = 'syn.emergencia.transicion_invalida';
export const CODIGO_SYN_DATOS_INVALIDOS = 'syn.datos_invalidos';

export const MENSAJES_EMERGENCIA: Readonly<Record<string, string>> = {
  [CODIGO_EMERGENCIA_EN_LINEA]:
    'La sucursal se conectó hace poco; revise su servidor antes de abrir.',
  [CODIGO_EMERGENCIA_NO_CONFIGURADA]:
    'Falta capturar los minutos sin conexión para permitir la emergencia.',
  [CODIGO_EMERGENCIA_ACTIVA]: 'Ya hay una emergencia abierta. Se actualizó la lista.',
  [CODIGO_EMERGENCIA_TRANSICION]:
    'La emergencia no está en un estado que permita esa acción. Se actualizó la lista.',
};

export const ESTADOS_DE_EMERGENCIA: Readonly<Record<string, string>> = {
  normal: 'Normal',
  emergencia: 'En emergencia',
  conciliando: 'Conciliando',
  cerrada: 'Cerrada',
};

export const ESTADOS_DE_CREDENCIAL: Readonly<Record<string, string>> = {
  activa: 'Activa',
  baja: 'De baja',
};

export const TEXTO_ABRIR_EMERGENCIA =
  'La sucursal dejará de vender en cuanto se conecte; solo se podrá vender de contado desde las PCs autorizadas.';
export const MENSAJE_ABRIR_CANCELADO =
  'No se abrió la emergencia: no se repitió el segundo factor.';
export const MENSAJE_CIERRE_CANCELADO =
  'No se pidió el cierre de la emergencia: no se repitió el segundo factor.';
export const MENSAJE_CREDENCIAL_CANCELADA =
  'No se guardó la credencial: no se repitió el segundo factor.';
export const MENSAJE_SUSPENSION_PENDIENTE = 'Suspensión pendiente de que la sucursal se conecte';
export const MENSAJE_MOTIVO_OBLIGATORIO = 'Escribe el motivo de la emergencia.';
export const MENSAJE_MOTIVO_LARGO = 'El motivo admite 500 caracteres como máximo.';
export const MENSAJE_CONTRASENA_OBLIGATORIA = 'Escribe la contraseña de emergencia.';
export const MENSAJE_USUARIO_OBLIGATORIO = 'Escribe el identificador del usuario.';
export const MENSAJE_USUARIO_FORMATO = 'El identificador del usuario no tiene el formato correcto.';
export const MENSAJE_PASOS_NO_DISPONIBLES =
  'Los pasos de la conciliación aún no están disponibles.';

export const MENSAJE_SIN_RED = 'No hay conexión con el portal. Revisa tu red e inténtalo de nuevo.';
export const MENSAJE_SERVIDOR = 'El portal no pudo responder. Inténtalo de nuevo en un momento.';
export const MENSAJE_NOMBRE = 'Escribe tu nombre (200 caracteres como máximo).';

/** Texto de la espera con los segundos que dijo `Retry-After`. */
export const mensajeDeEspera = (segundos: number) =>
  `Demasiados intentos. Podrás intentar de nuevo en ${segundos} s.`;

/**
 * Altas urgentes (IT-689; `RutasDeAltasUrgentesDelPortal`): motivo y estados de revisión, copiados a propósito (L4).
 * El único motivo de filtro es `codigo_repetido`.
 */
export const MOTIVOS_DE_ALTA_URGENTE: Readonly<Record<string, string>> = {
  codigo_repetido: 'Código repetido',
};

export const ESTADOS_DE_ALTA_URGENTE: Readonly<Record<string, string>> = {
  por_revisar: 'Por revisar',
  adoptado: 'Adoptada',
  unido: 'Unida',
};

export const MENSAJE_ALTA_NO_EXISTE = 'Ya no existe o no está a su alcance.';

/**
 * Adoptar y unir altas urgentes (IT-815; `ErroresCatalogo` de IT-802), copiados a propósito (L4). `core.datos_invalidos`
 * muestra el texto del servidor, que dice el campo.
 */
export const CODIGO_ALTA_TRANSICION = 'cat.concepto.transicion_invalida';
export const CODIGO_ALTA_SUSTITUTO = 'cat.concepto.sustituto_no_valido';
export const CODIGO_ALTA_CODIGO_REPETIDO = 'cat.concepto.codigo_repetido';

export const MENSAJES_DE_ALTAS: Readonly<Record<string, string>> = {
  [CODIGO_ALTA_TRANSICION]:
    'Esta alta ya se resolvió (adoptada o unida). Se cargó su estado actual; lo que escribiste sigue aquí.',
  [CODIGO_ALTA_SUSTITUTO]:
    'Ese concepto no sirve de sustituto: debe estar activo y no estar por revisar. Se cargó el detalle actual.',
  [CODIGO_ALTA_CODIGO_REPETIDO]: 'Ya hay un concepto con ese código. Escribe otro.',
};

export const MENSAJE_UNIR_SIN_CHOQUES =
  'No se puede unir: el sistema no encontró ningún concepto con el que choque esta alta.';
export const MENSAJE_ADOPTADA = 'La alta se adoptó.';
export const MENSAJE_UNIDA = 'La alta se unió al concepto elegido.';
export const MENSAJE_IMPORTE_NO_VALIDO =
  'Escribe el precio con punto decimal y sin comas, por ejemplo 1250.50.';
export const MENSAJE_CAMPO_VACIO = 'Este dato no puede quedar vacío.';
export const MENSAJE_ELIGE_SUSTITUTO = 'Elige el concepto al que se une.';

/**
 * Invitaciones y factores del portal (IT-915; `ErroresDelPortal` de IT-804 e IT-805), copiados a propósito (L4). Un código
 * que no esté aquí muestra el texto del servidor.
 */
export const CODIGO_INVITACION_USADA = 'portal.invitacion.usada';
export const CODIGO_FACTOR_TOPE = 'portal.factor.tope';
export const CODIGO_FACTOR_YA_CONFIRMADO = 'portal.factor.ya_confirmado';
export const CODIGO_FACTOR_ULTIMO = 'portal.factor.ultimo';

export const MENSAJES_INVITACIONES: Readonly<Record<string, string>> = {
  [CODIGO_INVITACION_USADA]:
    'La invitación ya se usó y no se puede cancelar. Se actualizó la lista.',
};

export const MENSAJES_FACTORES: Readonly<Record<string, string>> = {
  [CODIGO_FACTOR_TOPE]: 'Ya tienes el máximo de factores. Quita uno para agregar otro.',
  [CODIGO_FACTOR_YA_CONFIRMADO]: 'Ese factor ya estaba confirmado. Se actualizó la lista.',
  [CODIGO_FACTOR_ULTIMO]: 'No puedes quitar tu último factor confirmado.',
};

export const ESTADOS_DE_INVITACION: Readonly<Record<string, string>> = {
  pendiente: 'Pendiente',
  usada: 'Usada',
  vencida: 'Vencida',
};

export const MENSAJE_CANCELAR_INVITACION_CANCELADO =
  'No se canceló la invitación: no se repitió el segundo factor.';
export const MENSAJE_FACTOR_CANCELADO =
  'No se hizo el cambio de factores: no se repitió el segundo factor.';
export const MENSAJE_NOMBRE_FACTOR =
  'Escribe un nombre para el factor (80 caracteres como máximo).';
export const MENSAJE_CODIGO_FACTOR = 'Escribe el código de seis dígitos de la aplicación.';
