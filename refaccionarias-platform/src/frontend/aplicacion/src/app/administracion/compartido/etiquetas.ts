import type { TonoInsignia } from '@ui';
import type { EstadoSucursal, EstadoUsuario, TipoAlcance } from '@nucleo/administracion';
import type { EstadoAutorizacion } from '@nucleo/control';

export const ETIQUETA_ESTADO_USUARIO: Readonly<Record<EstadoUsuario, string>> = {
  activo: 'Activo',
  bloqueado: 'Bloqueado',
  desactivado: 'Desactivado',
};

export const TONO_ESTADO_USUARIO: Readonly<Record<EstadoUsuario, TonoInsignia>> = {
  activo: 'correcto',
  bloqueado: 'peligro',
  desactivado: 'neutra',
};

export const ETIQUETA_ESTADO_SUCURSAL: Readonly<Record<EstadoSucursal, string>> = {
  activa: 'Activa',
  suspendida: 'Suspendida',
  baja: 'De baja',
};

export const TONO_ESTADO_SUCURSAL: Readonly<Record<EstadoSucursal, TonoInsignia>> = {
  activa: 'correcto',
  suspendida: 'advertencia',
  baja: 'neutra',
};

export const ETIQUETA_ALCANCE: Readonly<Record<TipoAlcance, string>> = {
  organizacion: 'Toda la organización',
  empresa: 'Toda la empresa',
  sucursal: 'Una sucursal',
};

/** Texto sin acentos ni mayúsculas, para buscar. */
export function simplificarTexto(texto: string): string {
  return texto.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();
}

// ---- IT-020: autorizaciones, parámetros y módulos ----

export const ETIQUETA_ESTADO_AUTORIZACION: Readonly<Record<EstadoAutorizacion, string>> = {
  pendiente: 'Pendiente',
  aprobada: 'Aprobada',
  rechazada: 'Rechazada',
  vencida: 'Vencida',
  usada: 'Usada',
};

export const TONO_ESTADO_AUTORIZACION: Readonly<Record<EstadoAutorizacion, TonoInsignia>> = {
  pendiente: 'advertencia',
  aprobada: 'correcto',
  rechazada: 'peligro',
  vencida: 'neutra',
  usada: 'informacion',
};

export const ETIQUETA_NIVEL: Readonly<Record<string, string>> = {
  organizacion: 'Organización',
  empresa: 'Empresa',
  sucursal: 'Sucursal',
  omision: 'Valor por omisión',
};

/** El valor de un parámetro para mostrarlo: lógico en Sí/No, vacío en guion. */
export function textoDeValor(valor: unknown): string {
  if (valor === null || valor === undefined || valor === '') return '—';
  if (valor === true) return 'Sí';
  if (valor === false) return 'No';
  return String(valor);
}
