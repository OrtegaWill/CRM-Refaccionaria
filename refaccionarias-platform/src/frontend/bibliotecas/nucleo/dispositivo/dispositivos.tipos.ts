import type { TipoDispositivo } from './almacen-identidad';

/** Estados de una PC (SPEC-SYN-001 §7). `revocada` es definitiva: se activa de nuevo como otra PC. */
export type EstadoDispositivo = 'pendiente' | 'activa' | 'suspendida' | 'revocada';

/**
 * Una PC tal como la lista `GET /syn/dispositivos`. SPEC-SYN-001 §5 no enumera los campos de la
 * respuesta: se asumen `id`, `nombre`, `tipo`, `estado` y `ultimaActividadEn` (DEC-094, la última
 * actividad se registra a lo más cada 5 minutos). Pendiente de confirmar con el servidor.
 */
export interface Dispositivo {
  readonly id: string;
  readonly nombre: string;
  readonly tipo: TipoDispositivo;
  readonly estado: EstadoDispositivo;
  readonly ultimaActividadEn?: string | null;
}

/** `POST /syn/dispositivos/{id}/codigo` → 201. El código se muestra una sola vez. */
export interface CodigoDeEnrolamiento {
  readonly codigo: string;
  readonly venceEn: string;
}

/** `suspender`, `reactivar` y `revocar` (definitiva): `POST /syn/dispositivos/{id}/<accion>`. */
export type AccionDeDispositivo = 'suspender' | 'reactivar' | 'revocar';

export interface DatosDeDispositivoNuevo {
  readonly nombre: string;
  readonly tipo: TipoDispositivo;
}

/** `GET /syn/estado`: `central` vale `no-configurado` mientras no exista el central. */
export interface EstadoDeSincronizacion {
  readonly internet: boolean;
  readonly central: string;
}

export const TIPOS_DE_DISPOSITIVO: readonly TipoDispositivo[] = [
  'caja',
  'mostrador',
  'almacen',
  'administracion',
  'taller',
];

export const ETIQUETA_TIPO_DISPOSITIVO: Readonly<Record<TipoDispositivo, string>> = {
  caja: 'Caja',
  mostrador: 'Mostrador',
  almacen: 'Almacén',
  administracion: 'Administración',
  taller: 'Taller',
};

export const ETIQUETA_ESTADO_DISPOSITIVO: Readonly<Record<EstadoDispositivo, string>> = {
  pendiente: 'Pendiente de activar',
  activa: 'Activa',
  suspendida: 'Suspendida',
  revocada: 'Revocada',
};
