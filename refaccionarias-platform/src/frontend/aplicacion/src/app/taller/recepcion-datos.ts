import type {
  AbrirOrden,
  ClasePertenencia,
  ListaDeVerificacion,
  NivelCombustible,
} from '@nucleo/taller';

/** Pasos del asistente (SPEC-TAL-001 §6.1, punto 8). El paso «lista» solo existe si hay lista vigente. */
export type Paso =
  'cliente' | 'motivo' | 'ficha' | 'lista' | 'pertenencias' | 'revisar' | 'fotos' | 'firma';

export const TITULOS: Readonly<Record<Paso, string>> = {
  cliente: 'Cliente y unidad',
  motivo: 'Motivo y síntomas',
  ficha: 'Ficha de la unidad',
  lista: 'Lista de verificación',
  pertenencias: 'Pertenencias y daños',
  revisar: 'Revisar y abrir',
  fotos: 'Fotografías',
  firma: 'Firma o motivo',
};

export function pasosDe(hayLista: boolean): readonly Paso[] {
  return [
    'cliente',
    'motivo',
    'ficha',
    ...(hayLista ? (['lista'] as const) : []),
    'pertenencias',
    'revisar',
    'fotos',
    'firma',
  ];
}

/** Lo que se captura; es también el contenido del borrador. */
export interface Captura {
  clienteId: string | null;
  unidadId: string | null;
  motivo: string;
  sintomas: string;
  fechaPrometida: string;
  lectura: string;
  combustible: NivelCombustible | '';
  condiciones: string;
  observaciones: string;
  respuestas: Record<string, { respuesta: string; nota: string }>;
  pertenencias: { clase: ClasePertenencia; descripcion: string }[];
  paso: Paso;
}

export const capturaVacia = (): Captura => ({
  clienteId: null,
  unidadId: null,
  motivo: '',
  sintomas: '',
  fechaPrometida: '',
  lectura: '',
  combustible: '',
  condiciones: '',
  observaciones: '',
  respuestas: {},
  pertenencias: [],
  paso: 'cliente',
});

/** La lista vigente de ingreso para el tipo de unidad: la propia o, si no hay, la general (`tipoUnidadId` nulo). */
export function listaVigente(
  listas: readonly ListaDeVerificacion[],
  tipoUnidadId: string,
): ListaDeVerificacion | null {
  const activas = listas.filter((l) => l.activa && l.momento === 'ingreso' && l.puntos.length > 0);
  return (
    activas.find((l) => l.tipoUnidadId === tipoUnidadId) ??
    activas.find((l) => l.tipoUnidadId === null) ??
    null
  );
}

/** El paso que contiene un campo del `detalle` de un 422 `BR-TAL-020`. */
export function pasoDeCampo(campo: string): Paso {
  if (campo.startsWith('clienteId') || campo.startsWith('unidadId')) return 'cliente';
  if (campo.startsWith('motivoIngreso') || campo.startsWith('sintomas')) return 'motivo';
  if (campo.startsWith('recepcion.respuestas')) return 'lista';
  if (campo.startsWith('recepcion.pertenencias')) return 'pertenencias';
  return 'ficha';
}

/** Cuerpo de «Abrir» (SPEC-TAL-001 §6.1, punto 4). Sin textos en blanco: lo vacío no se manda. */
export function cuerpoDeAbrir(
  c: Captura,
  extra: {
    ordenId: string;
    borradorId: string;
    listaId: string | null;
    lectura: number | null;
    notaLectura: string;
    confirmarOrdenAbierta: boolean;
  },
): AbrirOrden {
  const t = (s: string) => (s.trim() === '' ? undefined : s.trim());
  const respuestas = Object.entries(c.respuestas)
    .filter(([, r]) => r.respuesta.trim() !== '')
    .map(([puntoId, r]) => ({
      puntoId,
      respuesta: r.respuesta.trim(),
      ...(t(r.nota) ? { nota: t(r.nota) } : {}),
    }));
  return {
    ordenId: extra.ordenId,
    clienteId: c.clienteId!,
    unidadId: c.unidadId!,
    borradorId: extra.borradorId,
    motivoIngreso: c.motivo.trim(),
    ...(t(c.sintomas) ? { sintomas: t(c.sintomas) } : {}),
    ...(t(c.fechaPrometida) ? { fechaPrometida: t(c.fechaPrometida) } : {}),
    recepcion: {
      ...(extra.lectura !== null ? { lecturaUso: extra.lectura } : {}),
      ...(t(extra.notaLectura) ? { lecturaMenorNota: t(extra.notaLectura) } : {}),
      ...(c.combustible ? { nivelCombustible: c.combustible } : {}),
      ...(t(c.condiciones) ? { condiciones: t(c.condiciones) } : {}),
      ...(t(c.observaciones) ? { observaciones: t(c.observaciones) } : {}),
      ...(extra.listaId ? { listaId: extra.listaId } : {}),
      respuestas,
      pertenencias: c.pertenencias.map((p) => ({
        clase: p.clase,
        descripcion: p.descripcion.trim(),
      })),
    },
    ...(extra.confirmarOrdenAbierta ? { confirmarOrdenAbierta: true } : {}),
  };
}
