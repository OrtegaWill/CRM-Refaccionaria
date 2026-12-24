import type { TonoInsignia } from '@ui';

/** «enDiagnostico» → «En diagnóstico»: textos de los estados que nombra la especificación; los demás se legibilizan. */
const ESTADOS: Readonly<Record<string, string>> = {
  recibida: 'Recibida',
  presupuestada: 'Presupuestada',
  autorizada: 'Autorizada',
  enEsperaRefaccion: 'En espera de refacción',
  enControlCalidad: 'En control de calidad',
  enDiagnostico: 'En diagnóstico',
  enProceso: 'En proceso',
  rechazada: 'Rechazada',
  terminada: 'Terminada',
  listaEntrega: 'Lista para entrega',
  cancelada: 'Cancelada',
};

const legible = (codigo: string): string => {
  const t = codigo
    .replace(/([a-z])([A-Z])/g, '$1 $2')
    .replace(/[_.]/g, ' ')
    .toLowerCase();
  return t.charAt(0).toUpperCase() + t.slice(1);
};

export const estadoLegible = (e: string): string => ESTADOS[e] ?? legible(e);
/** Los estados de una orden que tienen nombre (diseño 2026-12: filtro de «Órdenes»). */
export const ESTADOS_DE_ORDEN: readonly string[] = Object.keys(ESTADOS);
export const tonoDeEstado = (e: string): TonoInsignia =>
  e === 'cancelada' || e === 'rechazada' ? 'peligro' : 'neutra';

const ACCIONES: Readonly<Record<string, string>> = {
  editarRecepcion: 'Editar la recepción',
  aceptar: 'Registrar la aceptación',
  asignar: 'Asignar',
  cancelar: 'Cancelar la orden',
  clasificarConsumo: 'Clasificar consumo',
  registrarCalidad: 'Control de calidad',
  cerrar: 'Cerrar la orden',
  pasarACredito: 'Pasar a crédito',
  entregar: 'Entregar la unidad',
  cobroComplementario: 'Cobro complementario',
  crearPresupuesto: 'Crear presupuesto',
  terminarTrabajo: 'Terminar el trabajo',
};
export const ACTIVIDAD_TEXTO: Readonly<Record<string, string>> = {
  pendiente: 'Pendiente',
  enCurso: 'En curso',
  pausada: 'En pausa',
  terminada: 'Terminada',
  cancelada: 'Cancelada',
};
export const PAPEL_TEXTO: Readonly<Record<string, string>> = {
  diagnostico: 'Diagnóstico',
  responsable: 'Responsable',
  apoyo: 'Apoyo',
};
export const accionLegible = (a: string): string => ACCIONES[a] ?? legible(a);

export const COMBUSTIBLE = ['vacio', '1/4', '1/2', '3/4', 'lleno'] as const;
export const COMBUSTIBLE_TEXTO: Readonly<Record<string, string>> = {
  vacio: 'Vacío',
  '1/4': '1/4',
  '1/2': '1/2',
  '3/4': '3/4',
  lleno: 'Lleno',
};

export const CAMPOS_RECEPCION: readonly { valor: string; etiqueta: string }[] = [
  { valor: 'lectura_uso', etiqueta: 'Lectura de uso' },
  { valor: 'nivel_combustible', etiqueta: 'Nivel de combustible' },
  { valor: 'condiciones', etiqueta: 'Condiciones de la unidad' },
  { valor: 'sintomas', etiqueta: 'Síntomas' },
  { valor: 'fecha_prometida', etiqueta: 'Fecha prometida' },
  { valor: 'pertenencias', etiqueta: 'Pertenencias y daños' },
];

export const fechaHora = (iso: string | null | undefined): string => {
  if (!iso) return '';
  const d = new Date(iso);
  return isNaN(d.getTime())
    ? ''
    : d.toLocaleString('es-MX', { dateStyle: 'short', timeStyle: 'short' });
};

export const GRAVEDAD_TEXTO: Readonly<Record<string, string>> = {
  baja: 'Gravedad baja',
  media: 'Gravedad media',
  alta: 'Gravedad alta',
};
export const CLASE_TEXTO: Readonly<Record<string, string>> = {
  necesario: 'Necesario',
  recomendacion: 'Recomendación',
};
export const TIPO_DE_LINEA_TEXTO: Readonly<Record<string, string>> = {
  refaccion: 'Refacción',
  manoObra: 'Mano de obra',
  concepto: 'Concepto',
};
export const MEDIO_TEXTO: Readonly<Record<string, string>> = {
  presencial: 'Presencial',
  telefono: 'Teléfono',
  mensaje: 'Mensaje',
};

export const MOTIVOS_DE_DEVOLUCION: readonly { valor: string; etiqueta: string }[] = [
  { valor: 'sobrante', etiqueta: 'Sobró' },
  { valor: 'equivocada', etiqueta: 'Pieza equivocada' },
  { valor: 'danada', etiqueta: 'Dañada' },
  { valor: 'noCorresponde', etiqueta: 'No corresponde' },
];
export const CLASIFICACIONES: readonly { valor: string; etiqueta: string }[] = [
  { valor: 'garantia', etiqueta: 'Garantía' },
  { valor: 'cortesia', etiqueta: 'Cortesía' },
  { valor: 'cargoInterno', etiqueta: 'Cargo interno' },
];

/** «AAAA-MM-DD» a «DD/MM/AAAA», sin pasar por `Date` para no mover el día por el huso. */
export const fechaCorta = (f: string): string => f.slice(0, 10).split('-').reverse().join('/');

/** Alertas del tablero (SPEC-TAL-001 §6.1 punto 4): siempre con texto, no solo color. */
const ALERTAS: Readonly<Record<string, string>> = {
  retraso: 'Retrasada',
  complementarioPendiente: 'Trabajo adicional por autorizar',
  sinAceptacion: 'Sin aceptación',
  presupuestoVencido: 'Presupuesto vencido',
  refaccionFaltante: 'Falta refacción',
  incidencia: 'Incidencia',
  tramoAbierto: 'Trabajo sin cerrar más de 12 horas',
};
export const alertaLegible = (a: string): string => ALERTAS[a] ?? legible(a);
