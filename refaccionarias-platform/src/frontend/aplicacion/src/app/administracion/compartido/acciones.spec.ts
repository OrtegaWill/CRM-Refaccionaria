import { describe, expect, it } from 'vitest';
import { TEXTO_DE_ACCION_DESCONOCIDA, textoDeAccion } from './acciones';

describe('Textos de las acciones de VEN y POS (IT-042; DEC-137, DEC-148)', () => {
  it('cada acción de venta y caja se dice en palabras, nunca con su código', () => {
    const esperadas: Record<string, string> = {
      'ven.descuento.autorizar': 'Descuento mayor al permitido',
      'ven.precio.autorizar': 'Precio distinto al de lista',
      'ven.margen.autorizar': 'Venta por debajo del margen mínimo',
      'ven.cancelacion.autorizar': 'Cancelar una venta',
      'ven.devolucion.autorizar': 'Devolución de una venta',
      'ven.devolucion.autorizar_fuera_de_plazo': 'Devolución fuera del plazo',
      'ven.anticipo.autorizar': 'Devolver un anticipo',
      'pos.corte.autorizar_diferencia': 'Diferencia en el corte de caja',
    };
    for (const [codigo, texto] of Object.entries(esperadas)) {
      expect(textoDeAccion(codigo)).toBe(texto);
      expect(textoDeAccion(codigo)).not.toContain('.');
    }
  });

  it('una acción desconocida sigue con el texto genérico', () => {
    expect(textoDeAccion('otra.cosa.autorizar')).toBe(TEXTO_DE_ACCION_DESCONOCIDA);
  });
});
