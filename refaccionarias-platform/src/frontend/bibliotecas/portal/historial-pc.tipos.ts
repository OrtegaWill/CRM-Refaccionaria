/**
 * Historial de accesos de una PC (IT-698; SPEC-SYN-003 §6, fila F3). Los literales del contrato están copiados a
 * propósito del bloque «Contrato» de la ficha (L4): `GET /pcs/{id}/historial?tamano&antesDe` → `{elementos, siguiente}`.
 */
export interface EventoDeHistorial {
  readonly id: string;
  readonly ocurrio: string;
  readonly clase: string;
  readonly resultado: string | null;
  readonly motivo: string | null;
  readonly usuarioId: string | null;
  readonly tipoDeOrden: string | null;
  readonly cuantas: number | null;
  readonly hasta: string | null;
}

export interface PaginaDeHistorial {
  readonly elementos: readonly EventoDeHistorial[];
  /** Cursor opaco: se devuelve tal cual, nunca se arma ni se interpreta aquí. */
  readonly siguiente: string | null;
}

export const TAMANO_DE_PAGINA = 50;
export const TAMANO_MAXIMO = 200;

export const MENSAJE_HISTORIAL_SIN_PERMISO =
  'No tienes permiso para ver el historial de esta PC. Pídelo al administrador.';
export const MENSAJE_HISTORIAL_NO_EXISTE = 'Ya no existe o no está a su alcance.';

const SESION: Readonly<Record<string, string>> = {
  iniciada: 'Inició sesión',
  cerrada: 'Cerró sesión',
};
const MOTIVO_DE_RECHAZO: Readonly<Record<string, string>> = {
  suspendida: 'PC suspendida',
  revocada: 'PC revocada',
};
const ORDEN_TIPO: Readonly<Record<string, string>> = {
  suspenderPc: 'Suspender PC',
  revocarPc: 'Revocar PC',
  reactivarPc: 'Reactivar PC',
  altaPc: 'Alta de PC',
  renombrarPc: 'Renombrar PC',
  reasignarPc: 'Reasignar PC',
};
const ORDEN_ESTADO: Readonly<Record<string, string>> = {
  pendiente: 'pendiente',
  ejecutada: 'ejecutada',
  rechazada: 'rechazada',
  vencida: 'vencida',
  cancelada: 'cancelada',
};

export function usuarioCorto(id: string | null): string {
  return id ? id.slice(0, 8) : 'sin usuario';
}

function hora(iso: string): string {
  const d = new Date(iso);
  return Number.isNaN(d.getTime())
    ? iso
    : d.toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit' });
}

/** Texto de una fila de la línea de tiempo. Lo desconocido se muestra tal cual, sin inventar. */
export function textoDeEvento(e: EventoDeHistorial): string {
  if (e.clase === 'sesion') {
    const base = SESION[e.resultado ?? ''];
    if (e.resultado === 'rechazada') {
      return `Sesión rechazada: ${MOTIVO_DE_RECHAZO[e.motivo ?? ''] ?? e.motivo ?? 'sin motivo'}`;
    }
    return base ?? `Sesión: ${e.resultado ?? 'sin resultado'}`;
  }
  if (e.clase === 'rechazo') {
    const motivo = (MOTIVO_DE_RECHAZO[e.motivo ?? ''] ?? e.motivo ?? 'sin motivo').toLowerCase();
    const n = e.cuantas ?? 1;
    const rango = e.hasta ? ` entre ${hora(e.ocurrio)} y ${hora(e.hasta)}` : '';
    return `${n} ${n === 1 ? 'intento' : 'intentos'} de una ${motivo}${rango}`;
  }
  if (e.clase === 'orden') {
    const tipo = ORDEN_TIPO[e.tipoDeOrden ?? ''] ?? e.tipoDeOrden ?? 'sin tipo';
    const estado = ORDEN_ESTADO[e.resultado ?? ''] ?? e.resultado ?? 'sin estado';
    const quien = e.usuarioId ? `, pedida por ${usuarioCorto(e.usuarioId)}` : '';
    const detalle = e.motivo ? `. ${e.motivo}` : '';
    return `Orden ${tipo}: ${estado}${quien}${detalle}`;
  }
  return `${e.clase}${e.resultado ? `: ${e.resultado}` : ''}`;
}
