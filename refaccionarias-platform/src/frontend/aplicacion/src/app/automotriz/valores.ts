import type { OpcionSelector } from '@ui/pesados';

/**
 * Valores de arranque de posición y lado que fija el expediente (SPEC-AUT-001 §5.1, «Aplicaciones»). La lista
 * definitiva es del negocio y puede crecer (ejes de vehículo pesado, DP-08): estos valores no se amplían aquí.
 */
export const POSICIONES: readonly OpcionSelector[] = [
  { valor: 'delantera', etiqueta: 'Delantera' },
  { valor: 'trasera', etiqueta: 'Trasera' },
  { valor: 'noAplica', etiqueta: 'No aplica' },
];
export const LADOS: readonly OpcionSelector[] = [
  { valor: 'izquierdo', etiqueta: 'Izquierdo' },
  { valor: 'derecho', etiqueta: 'Derecho' },
  { valor: 'ambos', etiqueta: 'Ambos' },
  { valor: 'noAplica', etiqueta: 'No aplica' },
];

/** Los detalles de un error 422 `core.datos_invalidos` (`campo: mensaje`), para decirlos debajo del aviso. */
export function detalleDeError(cuerpo: Readonly<Record<string, unknown>> | undefined): string[] {
  const d = cuerpo?.['detalle'];
  return Array.isArray(d)
    ? d
        .slice(0, 5)
        .map((x: { campo?: string; mensaje?: string }) =>
          [x.campo, x.mensaje].filter(Boolean).join(': '),
        )
        .filter(Boolean)
    : [];
}
