import { describe, expect, it } from 'vitest';
import { ETIQUETA_NIVEL, textoDeValorConUnidad } from './etiquetas';

describe('Etiquetas de administración (IT-020; SPEC-CORE-002 §5.1)', () => {
  it('precisión 4: valor con unidad en es-MX y sin unidad como viene', () => {
    expect(textoDeValorConUnidad(10, 'porcentaje')).toBe('10 %');
    expect(textoDeValorConUnidad(1250, 'importe')).toBe('$1,250.00');
    expect(textoDeValorConUnidad(3, 'cantidad')).toBe('3 unidades');
    expect(textoDeValorConUnidad(1, 'cantidad')).toBe('1 unidad');
    expect(textoDeValorConUnidad(7)).toBe('7');
    expect(textoDeValorConUnidad(7, null)).toBe('7');
  });

  it('precisión 9: los cuatro niveles efectivos tienen etiqueta', () => {
    expect(ETIQUETA_NIVEL).toEqual({
      organizacion: 'Organización',
      empresa: 'Empresa',
      sucursal: 'Sucursal',
      omision: 'Valor por omisión',
    });
  });
});
