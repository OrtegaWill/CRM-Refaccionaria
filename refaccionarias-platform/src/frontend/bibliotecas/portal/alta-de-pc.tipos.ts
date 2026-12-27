/**
 * Contrato del alta de PC desde el portal, fase F2 (IT-693 e IT-697; SPEC-SYN-003 §6 y §8.3; DEC-283 O5). Los nombres se
 * copian del bloque «Contrato» de la ficha IT-697, no se suponen (L4). Los mensajes de esta fase viven aquí y no en
 * `portal.mensajes.ts` (reservado a IT-696).
 */
import type { OrdenEmitida } from './pcs-y-ordenes.tipos';

/** Cuerpo de `POST /sucursales/{id}/pcs`. */
export interface CuerpoDeAltaDePc {
  readonly nombre: string;
  readonly tipo: string;
}

/**
 * 202 de `POST /sucursales/{id}/pcs` y de `POST /pcs/{id}/codigo`. El `codigo` se muestra una sola vez: solo vive en la
 * señal del diálogo del código y se borra al cerrarlo.
 */
export interface CodigoDePcEmitido {
  readonly dispositivoId: string;
  readonly codigo: string;
  readonly venceEn: string;
  readonly orden: OrdenEmitida;
}

/** Tipos fijos de PC (migración `syn/0001`), en el orden de la ficha. */
export const TIPOS_DE_PC: Readonly<Record<string, string>> = {
  caja: 'Caja',
  mostrador: 'Mostrador',
  almacen: 'Almacén',
  administracion: 'Administración',
  taller: 'Taller',
};

/** Largo del nombre de una PC: 1 a 100 caracteres (decide también el servidor). */
export const LARGO_MAXIMO_DEL_NOMBRE = 100;

/** `altaPc` y «otro código» vencen a los 15 minutos de generarse (SPEC-SYN-003 §6, «Vencimiento»). */
export const MINUTOS_DE_VIGENCIA_DEL_CODIGO = 15;

/** Tipo de la orden de alta y estado «Sin conexión» de `GET /sucursales/estado`. */
export const TIPO_ORDEN_ALTA_PC = 'altaPc';
export const ESTADO_SIN_CONEXION = 'sinConexion';

export const CODIGO_ALTA_REPETIDA = 'syn.pc.alta_repetida';
export const CODIGO_TRANSICION_INVALIDA = 'syn.dispositivo.transicion_invalida';
export const CODIGO_NOMBRE_REPETIDO = 'syn.dispositivo.nombre_repetido';
export const CODIGO_TIPO_NO_VALIDO = 'syn.dispositivo.tipo_no_valido';
export const CODIGO_DATOS_INVALIDOS = 'syn.datos_invalidos';
export const CODIGO_TOPE_DE_LICENCIA = 'core.licencia.tope_alcanzado';
export const CODIGO_CODIGO_REPETIDO = 'syn.dispositivo.codigo_repetido';

/** Un mensaje por código del servidor (respuesta) o de la sucursal (`detalle` de la orden). */
export const MENSAJES_ALTA_DE_PC: Readonly<Record<string, string>> = {
  [CODIGO_ALTA_REPETIDA]:
    'Esta alta ya se había generado y su código no se puede volver a mostrar. Genera otro código.',
  [CODIGO_TRANSICION_INVALIDA]: 'La PC ya no está en un estado que permita generar un código.',
  [CODIGO_NOMBRE_REPETIDO]: 'Ya hay una PC con ese nombre en la sucursal (o un alta pendiente).',
  [CODIGO_TIPO_NO_VALIDO]: 'Elige un tipo de PC de la lista.',
  [CODIGO_DATOS_INVALIDOS]: 'Revisa el nombre y el tipo de la PC.',
  [CODIGO_TOPE_DE_LICENCIA]: 'La sucursal rechazó el alta: ya tiene todas las PCs de su licencia.',
  [CODIGO_CODIGO_REPETIDO]: 'La sucursal rechazó el código por repetido. Genera otro código.',
};

export const MENSAJE_NOMBRE_DE_LA_PC = 'Escribe el nombre de la PC, de 1 a 100 caracteres.';
export const MENSAJE_TIPO_DE_LA_PC = 'Elige el tipo de la PC.';
export const MENSAJE_ALTA_SIN_SEGUNDO_FACTOR =
  'No se generó el código: no se repitió el segundo factor.';
export const MENSAJE_SE_MUESTRA_UNA_VEZ =
  'Se muestra una sola vez. Anótalo ahora: al cerrar ya no se puede volver a ver.';
export const MENSAJE_CODIGO_VENCIDO = 'El código ya venció. Genera otro código.';
export const MENSAJE_SIN_ESTADO =
  'No se pudo saber si la sucursal está conectada: el código podría vencer antes de que se conecte.';
export const MENSAJE_ALTA_PENDIENTE =
  'La PC queda por crear hasta que la sucursal se conecte y se active con el código.';

/**
 * Aviso que sigue a «Se generó el código de la PC…» según el estado de la PC (SPEC-SYN-001 §5: `pendiente`, `activa`,
 * `suspendida`, `revocada`). Los textos de `activa` y `revocada` los aprobó el coordinador. `suspendida` no tiene
 * redacción aprobada: devuelve vacío (PENDIENTE DE REDACCIÓN para el coordinador).
 */
export function avisoDeAltaSegunEstado(estado: string): string {
  switch (estado) {
    case 'pendiente':
      return MENSAJE_ALTA_PENDIENTE;
    case 'activa':
      return 'ya está autorizada.';
    case 'revocada':
      return 'pide licencia o código nuevo.';
    default:
      return '';
  }
}

/** Texto de cada estado de `GET /sucursales/estado` (SPEC-SYN-003 §7.5), copiado a propósito (L4). */
export const ESTADOS_DE_CONEXION: Readonly<Record<string, string>> = {
  alDia: 'Al día',
  sinConexion: 'Sin conexión',
  atrasada: 'Atrasada',
  conError: 'Con error',
  actualizacionNecesaria: 'Actualización necesaria',
  sinEnlace: 'Sin enlazar',
};

/** Tarjetas de totales de la pantalla de PCs, en este orden. */
export const ESTADOS_DE_TOTALES: Readonly<Record<string, string>> = {
  activa: 'Activas',
  pendiente: 'Pendientes',
  suspendida: 'Suspendidas',
  revocada: 'Revocadas',
};

export const TEXTO_ORDEN_ALTA_PC = 'Alta de PC';

/** Un campo de texto del `cuerpo` de una orden (`nombre`, `tipo`); vacío si no viene. */
export function textoDelCuerpo(cuerpo: unknown, campo: string): string {
  const valor = (cuerpo as Record<string, unknown> | null)?.[campo];
  return typeof valor === 'string' ? valor : '';
}

/** `cuerpo.dispositivoId` de una orden de PC, si viene (sin él no se ofrece «Generar otro código»). */
export function dispositivoDeLaOrden(cuerpo: unknown): string | null {
  return textoDelCuerpo(cuerpo, 'dispositivoId') || null;
}

/** Hora y minuto locales, `HH:MM` en 24 horas. */
export function horaCorta(valor: number | string): string {
  return new Intl.DateTimeFormat('es-MX', {
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  }).format(new Date(valor));
}

/** Aviso previo con la sucursal sin conexión (DEC-283 O5); `hora` en HH:MM. */
export function avisoSinConexion(hora: string): string {
  return `La sucursal está sin conexión: el código vence a las ${hora}; si la sucursal no se conecta antes, habrá que generar otro.`;
}
