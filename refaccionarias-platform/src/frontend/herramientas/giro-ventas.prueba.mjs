import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';
import { PALABRAS_PROHIBIDAS, buscarGiro } from './palabras-giro.mjs';

// IT-033 (regla dura 2): las bibliotecas de ventas y de caja no conocen el giro automotriz, el de taller ni lo fiscal de
// México. «venta», «producto» y «parte» son el vocabulario propio de estas bibliotecas y se excluyen de la comparación.
const PROPIAS = new Set(['venta', 'ventas', 'producto', 'productos', 'parte', 'partes']);

describe('Las bibliotecas de ventas y de caja no conocen el giro (IT-033; regla dura 2)', () => {
  const archivos = archivosDe(['bibliotecas/nucleo/ventas', 'bibliotecas/nucleo/pos'], ['.ts'], {
    incluirPruebas: true,
  });

  it('hay archivos de ventas y de caja que revisar', () => {
    expect(archivos.length).toBeGreaterThan(8);
  });

  for (const a of archivos) {
    it(`${a.ruta} no menciona palabras del giro`, () => {
      expect(buscarGiro(a.texto).filter((p) => !PROPIAS.has(p))).toEqual([]);
    });
  }

  it('la lista del giro sí trae lo automotriz, lo de taller y lo fiscal', () => {
    for (const p of ['vehiculo', 'oem', 'taller', 'cfdi', 'rfc', 'pac'])
      expect(PALABRAS_PROHIBIDAS.has(p)).toBe(true);
  });
});
