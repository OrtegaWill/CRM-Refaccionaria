import { HttpErrorResponse } from '@angular/common/http';
import {
  MENSAJE_SERVIDOR,
  MENSAJE_SESION_VENCIDA,
  MENSAJE_SIN_PERMISO,
  MENSAJE_SIN_RED,
} from '../sesion/mensajes';
import { POLITICA_CONTRASENA } from '../sesion/politica-contrasena';
import type { CuerpoError } from '../sesion/sesion.tipos';

/**
 * Cómo se le presenta a la persona un error de la API de administración (IT-016, alcance 6).
 * - `no-existe`: 404; `version`: 409 de versión obsoleta (ofrece recargar); `conflicto`: otro 409
 *   (transición no válida); `regla`: 422 o 400; `permiso`: 403; `sesion`: 401; `sin-red`; `servidor`.
 */
export type ClaseDeError =
  'no-existe' | 'version' | 'conflicto' | 'regla' | 'permiso' | 'sesion' | 'sin-red' | 'servidor';

export interface ErrorUi {
  readonly clase: ClaseDeError;
  readonly codigo?: string;
  /** Texto para mostrar: nunca trae detalles internos (trazas, consultas, correlaciones). */
  readonly mensaje: string;
  /** El 409 de versión obsoleta pide recargar lo que se ve antes de volver a intentar. */
  readonly recargar: boolean;
}

export const MENSAJE_NO_EXISTE = 'No existe o no tienes acceso.';
export const MENSAJE_VERSION_OBSOLETA =
  'Otra persona cambió este registro mientras lo editabas. Recarga para ver la versión vigente; tus cambios no se guardaron.';
export const MENSAJE_TRANSICION = 'Esta acción no es válida en el estado actual del registro.';
export const MENSAJE_REGLA_GENERICA =
  'No se pudo completar la operación porque no cumple una regla.';
export const MENSAJE_PETICION = 'Revisa los datos e inténtalo de nuevo.';

/** Textos de los 422 y 409 de CORE por código (catalogo-api §1, IT-011 e IT-015). */
const MENSAJES_POR_CODIGO: Readonly<Record<string, string>> = {
  'core.datos_invalidos': 'Revisa los datos: alguno no es válido.',
  'core.asignacion.repetida': 'El usuario ya tiene esa asignación.',
  'core.asignacion.fuera_de_la_empresa': 'Ese alcance no pertenece a tu empresa.',
  'core.asignacion.alcance_excede_el_propio': 'No puedes asignar un alcance mayor que el tuyo.',
  'core.empresa.identificador_fiscal_repetido':
    'Ya existe una empresa con ese identificador fiscal.',
  'core.empresa.ultimo_administrador':
    'No se puede quitar al último administrador de la empresa: asigna ese acceso a otra persona primero.',
  'core.organizacion.nombre_repetido': 'Ya existe una organización con ese nombre.',
  'core.rol.escalada_de_permisos':
    'No puedes conceder permisos que tú no tienes, ni con un límite mayor al tuyo.',
  'core.rol.nombre_repetido': 'Ya existe un rol con ese nombre.',
  'core.rol.permiso_desconocido': 'Alguno de los permisos elegidos no existe.',
  'core.sucursal.codigo_repetido': 'Ya existe una sucursal con ese código.',
  'core.sucursal.es_la_de_la_sesion':
    'No puedes suspender ni dar de baja la sucursal en la que estás trabajando.',
  'core.sucursal.suspension_impedida':
    'La sucursal no se puede suspender ni dar de baja mientras tenga pendientes. Resuélvelos primero.',
  'core.usuario.nombre_acceso_repetido': 'Ya existe un usuario con ese nombre de acceso.',
  'core.usuario.contrasena_no_cumple_politica': 'La contraseña no cumple la política.',
  'core.usuario.transicion_invalida': MENSAJE_TRANSICION,
  'core.sucursal.transicion_invalida': MENSAJE_TRANSICION,
  'core.rol.semilla_no_editable': 'Un rol semilla no se edita. Cópialo y cambia la copia.',
};

export const CODIGO_VERSION_OBSOLETA = 'core.version_obsoleta';
export const CODIGO_CONTRASENA_NO_CUMPLE_POLITICA = 'core.usuario.contrasena_no_cumple_politica';
export const CODIGO_DATOS_INVALIDOS = 'core.datos_invalidos';

/** Motivo de cada regla de la política de contraseña, por el código que trae `detalle` (IT-015). */
const MOTIVOS_DE_POLITICA: Readonly<Record<string, string>> = {
  largo: `no tiene el largo permitido (de ${POLITICA_CONTRASENA.minimo} a ${POLITICA_CONTRASENA.maximo} caracteres)`,
  'contiene-usuario': 'contiene el nombre de acceso',
  comun: 'es demasiado común',
  repetida: 'es igual a la actual o a la anterior',
};

/** Máximo de motivos y de caracteres por motivo que se muestran de un `detalle` del servidor. */
const MAXIMO_DE_MOTIVOS = 3;
const MAXIMO_DE_CARACTERES = 200;

function cuerpoDe(e: HttpErrorResponse): CuerpoError | null {
  return typeof e.error === 'object' && e.error !== null ? (e.error as CuerpoError) : null;
}

/** Motivos de un 422 `datos_invalidos`: reglas por campo que el servidor da para que se corrijan (acotados). */
function motivosDeDatos(cuerpo: CuerpoError | null): string[] {
  const detalle = cuerpo?.detalle;
  if (!Array.isArray(detalle)) return [];
  return detalle
    .map((d) => d?.mensaje)
    .filter(
      (m): m is string => typeof m === 'string' && m.length > 0 && m.length <= MAXIMO_DE_CARACTERES,
    )
    .slice(0, MAXIMO_DE_MOTIVOS);
}

/**
 * Motivos de la política de contraseña: el servidor manda el código de cada regla incumplida en
 * `detalle[].mensaje`; se traducen aquí. Un código que no se conoce se descarta (no se muestra texto ajeno).
 */
export function motivosDePolitica(cuerpo: CuerpoError | null): string[] {
  const detalle = cuerpo?.detalle;
  if (!Array.isArray(detalle)) return [];
  const vistos = new Set<string>();
  for (const d of detalle) {
    const motivo = typeof d?.mensaje === 'string' ? MOTIVOS_DE_POLITICA[d.mensaje] : undefined;
    if (motivo) vistos.add(motivo);
  }
  return [...vistos];
}

/** Traduce cualquier fallo de una llamada de administración al error que se le muestra a la persona. */
export function errorUi(e: unknown): ErrorUi {
  if (!(e instanceof HttpErrorResponse)) {
    return { clase: 'servidor', mensaje: MENSAJE_SERVIDOR, recargar: false };
  }
  if (e.status === 0) return { clase: 'sin-red', mensaje: MENSAJE_SIN_RED, recargar: false };
  const cuerpo = cuerpoDe(e);
  const codigo = typeof cuerpo?.codigo === 'string' ? cuerpo.codigo : undefined;
  switch (e.status) {
    case 400:
      return { clase: 'regla', codigo, mensaje: MENSAJE_PETICION, recargar: false };
    case 401:
      return { clase: 'sesion', codigo, mensaje: MENSAJE_SESION_VENCIDA, recargar: false };
    case 403:
      return { clase: 'permiso', codigo, mensaje: MENSAJE_SIN_PERMISO, recargar: false };
    case 404:
      return { clase: 'no-existe', codigo, mensaje: MENSAJE_NO_EXISTE, recargar: false };
    case 409:
      return codigo === CODIGO_VERSION_OBSOLETA
        ? { clase: 'version', codigo, mensaje: MENSAJE_VERSION_OBSOLETA, recargar: true }
        : {
            clase: 'conflicto',
            codigo,
            mensaje: (codigo && MENSAJES_POR_CODIGO[codigo]) || MENSAJE_TRANSICION,
            recargar: false,
          };
    case 422: {
      const base = (codigo && MENSAJES_POR_CODIGO[codigo]) || MENSAJE_REGLA_GENERICA;
      let motivos: string[] = [];
      if (codigo === CODIGO_CONTRASENA_NO_CUMPLE_POLITICA) motivos = motivosDePolitica(cuerpo);
      else if (codigo === CODIGO_DATOS_INVALIDOS) motivos = motivosDeDatos(cuerpo);
      const mensaje = motivos.length
        ? codigo === CODIGO_CONTRASENA_NO_CUMPLE_POLITICA
          ? `${base} La contraseña ${motivos.join('; ')}.`
          : `${base} ${motivos.join(' ')}`
        : base;
      return { clase: 'regla', codigo, mensaje, recargar: false };
    }
    default:
      return { clase: 'servidor', codigo, mensaje: MENSAJE_SERVIDOR, recargar: false };
  }
}
