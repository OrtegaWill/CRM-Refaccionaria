// Falsos positivos del guion del rediseño (F2/F3 de la prueba a fondo): un combo que elige a qué se aplica una acción o qué
// fuente se ve no es un filtro y no debe exigir «Todos».
import { describe, expect, it } from 'vitest';
import { pideTodos } from './rediseno.mjs';

describe('guion del rediseño: qué combos son filtros', () => {
  it('Caja > Mi turno: el combo «Caja» del formulario «Abrir turno» no es un filtro', () => {
    expect(pideTodos('turno|Caja')).toBe(false);
  });
  it('DEC-320 a: Seguimiento > Por seguir: el combo «Documento» ya lleva «Todos» y se le exige', () => {
    expect(pideTodos('cotizaciones|Documento')).toBe(true);
  });
  it('un filtro real sigue exigiendo «Todos»', () => {
    expect(pideTodos('documentos|Estado')).toBe(true);
  });
});
