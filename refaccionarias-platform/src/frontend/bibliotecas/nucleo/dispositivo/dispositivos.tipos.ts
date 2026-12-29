import type { TipoDispositivo } from './almacen-identidad';

/**
 * Estados de una PC (SPEC-SYN-001 §7; enmienda §7). `revocada` deja de operar; «Autorizar de nuevo» con un código la
 * devuelve a `activa` y conserva su nombre, su caja y su historial.
 */
export type EstadoDispositivo = 'pendiente' | 'activa' | 'suspendida' | 'revocada';

/**
 * Una PC en listas y consultas (SPEC-SYN-001 §5, «Precisiones del contrato»). Las fechas son ISO 8601
 * y valen `null` si no aplican; la última actividad se registra a lo más cada 5 minutos (DEC-094).
 */
export interface Dispositivo {
  readonly id: string;
  readonly nombre: string;
  readonly tipo: TipoDispositivo;
  readonly estado: EstadoDispositivo;
  readonly sucursalId: string;
  readonly descripcion: { readonly navegador: string; readonly sistema: string };
  readonly activadaEn: string | null;
  readonly ultimaActividadEn: string | null;
  readonly version: number;
  /** Dónde guarda su llave el equipo (IT-851; enmienda §5). `null` mientras no tenga la del método nuevo. */
  readonly proteccion: ProteccionDeDispositivo | null;
  /** `equipo`: certificado del equipo físico; `navegador`: llave del método anterior. */
  readonly metodo: MetodoDeDispositivo;
  /** Vencimiento del código vigente, si lo hay. Nunca el código. */
  readonly codigoVenceEn: string | null;
}

export type ProteccionDeDispositivo = 'tpm' | 'software' | 'archivo';
export type MetodoDeDispositivo = 'equipo' | 'navegador';

/** `PATCH /syn/dispositivos/{id}`: nombre y tipo con la `version` leída (IT-851). No toca la autorización. */
export interface CambiosDeDispositivo {
  readonly nombre?: string;
  readonly tipo?: TipoDispositivo;
  readonly version: number;
}

/** `POST /syn/dispositivos/{id}/codigo` → 201. El código se muestra una sola vez. */
export interface CodigoDeEnrolamiento {
  readonly codigo: string;
  readonly venceEn: string;
}

/** `suspender`, `reactivar` y `revocar`: `POST /syn/dispositivos/{id}/<accion>`. */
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
  'movil',
  'tableta',
];

/** Teléfonos y tabletas se autorizan en `/autorizar-equipo`, no con el programa de la PC (IT-1118). */
export function esTelefonoOTableta(tipo: TipoDispositivo | null): boolean {
  return tipo === 'movil' || tipo === 'tableta';
}

export const ETIQUETA_TIPO_DISPOSITIVO: Readonly<Record<TipoDispositivo, string>> = {
  caja: 'Caja',
  mostrador: 'Mostrador',
  almacen: 'Almacén',
  administracion: 'Administración',
  taller: 'Taller',
  movil: 'Teléfono',
  tableta: 'Tableta',
};

export const ETIQUETA_ESTADO_DISPOSITIVO: Readonly<Record<EstadoDispositivo, string>> = {
  pendiente: 'Pendiente de activar',
  activa: 'Activa',
  suspendida: 'Suspendida',
  revocada: 'Revocada',
};

export const ETIQUETA_PROTECCION: Readonly<Record<ProteccionDeDispositivo, string>> = {
  tpm: 'TPM',
  software: 'Software',
  archivo: 'Archivo',
};

/** Texto de la protección; sin protección registrada, «—». */
export const etiquetaDeProteccion = (p: ProteccionDeDispositivo | null): string =>
  p ? ETIQUETA_PROTECCION[p] : '—';

export const ETIQUETA_METODO: Readonly<Record<MetodoDeDispositivo, string>> = {
  equipo: 'Equipo',
  navegador: 'Navegador',
};
