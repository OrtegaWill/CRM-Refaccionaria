// IT-897: el guion `reportes` consulta el día en que vendió aunque cruce la medianoche de la sucursal.
import { describe, expect, it } from 'vitest';
import { diaDeVenta, diaLocal } from './navegador/dia-de-venta.mjs';

const instante = (iso) => Date.parse(iso);

describe('diaDeVenta (IT-897)', () => {
  it('vende a las 23:59:50 de la sucursal y consulta a las 00:00:30: sigue en el día de la venta y lo nota', () => {
    let ahora = instante('2026-12-25T05:59:50Z'); // 23:59:50 del 24 en la sucursal (UTC−6)
    const v = diaDeVenta(() => ahora);
    expect(v.dia).toBe('2026-12-24');
    expect(v.cruzo()).toBe(false);
    ahora = instante('2026-12-25T06:00:30Z'); // 00:00:30 del 25
    expect(v.cruzo()).toBe(true);
    expect(v.dia).toBe('2026-12-24');
    expect(diaLocal(ahora)).toBe('2026-12-25');
  });

  it('sin cruzar la medianoche no cambia nada', () => {
    const ahora = instante('2026-12-25T18:00:00Z');
    const v = diaDeVenta(() => ahora);
    expect(v.dia).toBe('2026-12-25');
    expect(v.cruzo()).toBe(false);
  });
});
