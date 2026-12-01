import type { TonoInsignia } from '@ui';
import type { EstadoSucursal, EstadoUsuario, TipoAlcance } from '@nucleo/administracion';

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
