import { MENSAJES_DEVOLUCION } from './devoluciones.mensajes';

/** Cada error que el servidor puede devolver al reembolsar tiene un texto claro, con literales propios (IT-054, parte 2). */
describe('MENSAJES_DEVOLUCION: errores de reembolsos y devoluciones (IT-054)', () => {
  const CODIGOS = [
    'pos.reembolso.excede_pagado',
    'pos.reembolso.forma_no_permitida',
    'pos.reembolso.orden_no_valido',
    'pos.reembolso.excede_efectivo',
    'ven.reembolso.excede_pagado',
    'ven.devolucion.excede_pagado',
    'ven.devolucion.abonos_a_saldo_favor',
    'ven.devolucion.motivo_requerido',
    'ven.almacen.no_definido',
  ];

  for (const codigo of CODIGOS)
    it(`${codigo}: tiene un texto en español, sin el código`, () => {
      const t = MENSAJES_DEVOLUCION[codigo];
      expect(t).toBeTruthy();
      expect(t.length).toBeGreaterThan(30);
      expect(t).not.toContain(codigo);
    });

  it('pos.reembolso.excede_efectivo no revela el efectivo del turno (corte a ciegas)', () => {
    const t = MENSAJES_DEVOLUCION['pos.reembolso.excede_efectivo'];
    expect(t).not.toMatch(/\d|\$/);
    expect(t).toContain('supervisor');
  });

  it('ven.devolucion.abonos_a_saldo_favor manda a «Saldo a favor»', () => {
    expect(MENSAJES_DEVOLUCION['ven.devolucion.abonos_a_saldo_favor']).toContain('Saldo a favor');
  });
});

describe('IT-350 SPEC-VEN-003 §5.1: ven.devolucion.destino_no_valido', () => {
  it('cubre el servicio u origen y el almacén que no corresponde al destino', () => {
    const t = MENSAJES_DEVOLUCION['ven.devolucion.destino_no_valido'];
    expect(t).toContain('servicio');
    expect(t).toContain('otro módulo');
    expect(t).toContain('el almacén de regreso debe corresponder al destino');
    expect(t).toContain('otro almacén');
  });
});
