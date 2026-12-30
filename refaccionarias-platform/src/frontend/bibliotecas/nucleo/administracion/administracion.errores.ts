import { HttpErrorResponse } from '@angular/common/http';
import {
  CODIGO_MODULO_NO_ADMITIDO,
  MENSAJE_CREDENCIALES,
  MENSAJE_MODULO_NO_ADMITIDO,
  MENSAJE_SERVIDOR,
  MENSAJE_SESION_VENCIDA,
  MENSAJE_SIN_PERMISO,
  MENSAJE_SIN_RED,
} from '../sesion/mensajes';
import { motivosDePolitica } from '../sesion/politica-contrasena';
import type { CuerpoError } from '../sesion/sesion.tipos';

/**
 * Cómo se le presenta a la persona un error de la API de administración (IT-016, alcance 6).
 * - `no-existe`: 404; `version`: 409 de versión obsoleta (ofrece recargar); `conflicto`: otro 409
 *   (transición no válida); `regla`: 422 o 400; `permiso`: 403; `sesion`: 401; `sin-red`; `servidor`.
 */
export type ClaseDeError =
  | 'no-existe'
  | 'version'
  | 'conflicto'
  | 'regla'
  | 'permiso'
  | 'sesion'
  | 'sin-red'
  | 'servidor'
  | 'credenciales'
  | 'autorizacion';

/** Un elemento del `detalle` de un error de módulos: el código del módulo y, si viene, qué pasa con él. */
export interface DetalleDeModulo {
  readonly modulo: string;
  readonly mensaje?: string;
}

export interface ErrorUi {
  readonly clase: ClaseDeError;
  readonly codigo?: string;
  /** Texto para mostrar: nunca trae detalles internos (trazas, consultas, correlaciones). */
  readonly mensaje: string;
  /** El 409 de versión obsoleta pide recargar lo que se ve antes de volver a intentar. */
  readonly recargar: boolean;
  /** Elementos del `detalle` del servidor que la pantalla lista (por ejemplo, módulos de un 422 `core.modulo.*`; IT-020). */
  readonly detalle?: readonly DetalleDeModulo[];
}

export const MENSAJE_NO_EXISTE = 'No existe o no tienes acceso.';
export const MENSAJE_VERSION_OBSOLETA =
  'Otra persona cambió este registro mientras usted lo editaba. Recargue para ver la versión vigente; sus cambios no se guardaron.';
export const MENSAJE_TRANSICION = 'Esta acción no es válida en el estado actual del registro.';
export const MENSAJE_REGLA_GENERICA =
  'No se pudo completar la operación porque no cumple una regla.';
export const MENSAJE_REQUIERE_AUTORIZACION =
  'Esta acción necesita la autorización de otra persona. La solicitud queda pendiente: cuando la autorice, vuelva a guardar con los mismos datos y la operación termina.';
export const MENSAJE_PETICION = 'Revise los datos e inténtelo de nuevo.';

/** Textos de los 422 y 409 de CORE por código (catalogo-api §1, IT-011 e IT-015). */
const MENSAJES_POR_CODIGO: Readonly<Record<string, string>> = {
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
  'core.parametro.referencia_invalida':
    'Eso ya no está disponible: no existe, está inactivo o es de otra empresa o sucursal. Elige otro de la lista.',
  'core.catalogo.tipo_no_declarado': 'Elija un tipo de la lista: ningún módulo usa ese.',
  'core.asignacion.repetida': 'El usuario ya tiene esa asignación.',
  'core.asignacion.fuera_de_la_empresa': 'Ese alcance no pertenece a su empresa.',
  'core.asignacion.alcance_excede_el_propio': 'No puede asignar un alcance mayor que el suyo.',
  'core.empresa.identificador_fiscal_repetido':
    'Ya existe una empresa con ese identificador fiscal.',
  'core.empresa.ultimo_administrador':
    'No se puede quitar al último administrador de la empresa: asigne ese acceso a otra persona primero.',
  'core.organizacion.nombre_repetido': 'Ya existe una organización con ese nombre.',
  'core.rol.escalada_de_permisos':
    'No puede conceder permisos que usted no tiene, ni con un límite mayor al suyo.',
  'core.rol.nombre_repetido': 'Ya existe un rol con ese nombre.',
  'core.rol.permiso_desconocido': 'Alguno de los permisos elegidos no existe.',
  'core.sucursal.codigo_repetido': 'Ya existe una sucursal con ese código.',
  'core.sucursal.es_la_de_la_sesion':
    'No puede suspender ni dar de baja la sucursal en la que está trabajando.',
  'core.sucursal.suspension_impedida':
    'La sucursal no se puede suspender ni dar de baja mientras tenga pendientes. Resuélvalos primero.',
  'core.usuario.nombre_acceso_repetido': 'Ya existe un usuario con ese nombre de acceso.',
  'core.usuario.contrasena_no_cumple_politica': 'La contraseña no cumple la política.',
  'core.usuario.transicion_invalida': MENSAJE_TRANSICION,
  'core.sucursal.transicion_invalida': MENSAJE_TRANSICION,
  'core.rol.semilla_no_editable': 'Un rol semilla no se edita. Cópielo y cambie la copia.',
  // SPEC-CORE-002 §5.1 (IT-020).
  'core.autorizacion.limite_insuficiente':
    'El límite de esa persona no alcanza para autorizar este valor. Pida a alguien con un límite mayor.',
  'core.autorizacion.autoautorizacion_no_permitida':
    'No puedes autorizar tu propia solicitud. Pide a otra persona que la autorice.',
  'core.autorizacion.transicion_invalida':
    'Esta solicitud ya fue resuelta, venció o ya se usó. Actualice la lista.',
  'core.autorizacion.motivo_requerido': 'Escriba el motivo de la autorización.',
  'core.autorizacion.no_valida':
    'La autorización ya no sirve: venció, ya se usó o es de otra operación.',
  'core.parametro.fuera_de_rango': 'El valor está fuera del rango permitido para este parámetro.',
  'core.parametro.nivel_no_permitido': 'Este parámetro no admite una excepción en ese nivel.',
  'core.parametro.tipo_invalido': 'El valor no es del tipo que pide este parámetro.',
  'core.catalogo.clave_repetida': 'Ya existe un elemento con esa clave en este catálogo.',
  'core.catalogo.efectivo_con_turnos_abiertos':
    'No se puede desactivar una forma de pago en efectivo mientras haya turnos de caja abiertos. Haga el corte de esos turnos y vuelva a intentarlo.',
  'core.catalogo.en_uso':
    'No se puede desactivar: ya se usa en documentos o configuraciones. Déjelo activo.',
  'core.serie.repetida': 'Ya hay una serie para esta sucursal y este tipo de documento.',
  'core.serie.no_disponible':
    'No hay una serie de folios activa para este documento en la sucursal. Pida al administrador que la active en Series.',
  'core.serie.con_folios':
    'La serie ya entregó folios: su prefijo y su longitud no se cambian. Cree otra serie o desactive esta.',
  'core.serie.prefijo_repetido': 'Otra serie de la empresa ya usa ese prefijo.',
  'core.asignacion.permiso_exige_alcance_de_empresa':
    'El rol tiene permisos que exigen alcance de toda la empresa. Asígnelo con alcance de empresa.',
  'core.empresa.zona_con_operacion':
    'La zona horaria no se cambia cuando la empresa ya tiene operación fechada.',
  'core.sucursal.zona_con_operacion':
    'La zona horaria de esta sucursal no se cambia cuando la empresa ya tiene operación fechada.',
  'core.sucursal.zona_invalida': 'La zona horaria no es un identificador IANA válido.',
  'core.serie.retroceso_no_permitido':
    'El siguiente folio no puede ser menor que el actual: los folios no se reutilizan.',
  'core.modulo.dependencia_faltante':
    'No se puede habilitar: antes hay que habilitar los módulos de los que depende.',
  'core.modulo.requerido_por':
    'No se puede deshabilitar: otros módulos habilitados dependen de este.',
  'core.modulo.procesos_abiertos':
    'No se puede deshabilitar: el módulo tiene procesos abiertos. Ciérrelos primero.',
  'core.modulo.obligatorio': 'Este módulo es obligatorio y no se puede deshabilitar.',
  'core.archivo.tipo_no_permitido': 'Ese tipo de archivo no está permitido.',
  'core.archivo.demasiado_grande': 'El archivo es demasiado grande.',
  'core.archivo.disco_lleno':
    'El disco del servidor está casi lleno y no recibe archivos nuevos. Avise al administrador.',
  'core.idempotencia.cuerpo_distinto':
    'Esta operación ya se había enviado con otros datos. Vuelva a intentarla.',
};

export const CODIGO_VERSION_OBSOLETA = 'core.version_obsoleta';
export const CODIGO_CONTRASENA_NO_CUMPLE_POLITICA = 'core.usuario.contrasena_no_cumple_politica';
export const CODIGO_DATOS_INVALIDOS = 'core.datos_invalidos';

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
 * Elementos del `detalle` de un error de módulos: `[ { campo: <codigoModulo>, mensaje } ]` (SPEC-CORE-002 §5.1,
 * precisión 7), también en `procesos_abiertos`. Un texto suelto se toma como el código del módulo.
 */
function elementosDeDetalle(cuerpo: CuerpoError | null): DetalleDeModulo[] {
  const detalle = cuerpo?.detalle as readonly unknown[] | undefined;
  if (!Array.isArray(detalle)) return [];
  const lista: DetalleDeModulo[] = [];
  for (const d of detalle) {
    const campo = typeof d === 'string' ? d : (d as { campo?: unknown } | null)?.campo;
    const mensaje =
      typeof d === 'string' ? undefined : (d as { mensaje?: unknown } | null)?.mensaje;
    if (typeof campo !== 'string' || campo.length === 0 || campo.length > MAXIMO_DE_CARACTERES) {
      continue;
    }
    const texto =
      typeof mensaje === 'string' && mensaje.length > 0 && mensaje.length <= MAXIMO_DE_CARACTERES
        ? mensaje
        : undefined;
    lista.push({ modulo: campo, ...(texto ? { mensaje: texto } : {}) });
  }
  return lista.slice(0, 20);
}

/** 401 uniforme de unas credenciales de autorizador que no se pudieron verificar (IT-020, DEC-085). */
export const CODIGO_CREDENCIALES_NO_VALIDAS = 'core.sesion.credenciales_o_acceso_no_validos';

export { motivosDePolitica };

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
    case 428:
      // Lo normal es que el interceptor de autorización lo atienda; esto cubre al que ya se mostró (IT-020).
      return {
        clase: 'autorizacion',
        codigo,
        mensaje: MENSAJE_REQUIERE_AUTORIZACION,
        recargar: false,
      };
    case 401:
      // Las credenciales de un autorizador mal capturadas no son una sesión vencida (IT-020).
      if (codigo === CODIGO_CREDENCIALES_NO_VALIDAS)
        return { clase: 'credenciales', codigo, mensaje: MENSAJE_CREDENCIALES, recargar: false };
      return { clase: 'sesion', codigo, mensaje: MENSAJE_SESION_VENCIDA, recargar: false };
    case 403:
      if (codigo === CODIGO_MODULO_NO_ADMITIDO)
        return { clase: 'permiso', codigo, mensaje: MENSAJE_MODULO_NO_ADMITIDO, recargar: false };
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
      const lista = codigo?.startsWith('core.modulo.') ? elementosDeDetalle(cuerpo) : [];
      return {
        clase: 'regla',
        codigo,
        mensaje,
        recargar: false,
        ...(lista.length ? { detalle: lista } : {}),
      };
    }
    default:
      return { clase: 'servidor', codigo, mensaje: MENSAJE_SERVIDOR, recargar: false };
  }
}
