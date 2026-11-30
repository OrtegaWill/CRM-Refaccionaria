import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';
import { buscarGiro } from './palabras-giro.mjs';

describe('La biblioteca ui no conoce el giro (IT-002, T6; regla dura 2, NFR-MAN-02)', () => {
  const archivos = archivosDe(['bibliotecas/ui'], ['.ts', '.html', '.css'], {
    incluirPruebas: true,
  });

  it('hay archivos de ui que revisar', () => {
    expect(archivos.length).toBeGreaterThan(15);
  });

  for (const a of archivos) {
    it(`${a.ruta} no menciona palabras del giro`, () => {
      expect(buscarGiro(a.texto)).toEqual([]);
    });
  }

  describe('el detector', () => {
    it('falla con una palabra prohibida en un identificador, con y sin acento, y en camelCase', () => {
      expect(buscarGiro('const totalVenta = 1;')).toEqual(['venta']);
      expect(buscarGiro('// Número de refacción')).toEqual(['refaccion']);
      expect(buscarGiro('class BotonFactura {}')).toEqual(['factura']);
      expect(buscarGiro('<span>Placa del vehículo</span>')).toEqual(
        expect.arrayContaining(['placa', 'vehiculo']),
      );
    });
    it('no marca texto genérico del Design System', () => {
      expect(
        buscarGiro('Botón, campo, insignia, aviso y tecla. Disponible, Guardar, Cancelar.'),
      ).toEqual([]);
    });
  });
});
